using Extras.Core;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Ripping;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>How the rip went: the exit code, each title's outcome, and whether the user stopped it.</summary>
    private sealed record RipResult(int ExitCode, IReadOnlyList<RipOutcome> Outcomes, bool Stopped);

    /// <summary>Rips the ticked titles in disc order, then shows what was saved.</summary>
    private async Task<RipResult> RipAsync(MakeMkvClient makeMkv, OpticalDrive drive, RipPlan plan, CancellationToken cancellationToken)
    {
        Ui.Step("Ripping");
        using var awake = KeepAwake.Start();
        Ui.Info("Press Ctrl+C to stop. The title being ripped is abandoned; finished files are kept."
                + (awake.Active ? " The computer won't go to sleep until it's done." : ""));

        var paths = plan.Paths();
        var ticked = plan.Ticked.OrderBy(t => t.Title.Index).ToList();
        var outcomes = new List<RipOutcome>();
        var stopped = false;

        LibraryWriter writer;
        try
        {
            writer = LibraryWriter.Start(plan.MovieFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Ui.Error($"Couldn't create {plan.MovieFolder}: {e.Message}");
            return new RipResult(1, [], false);
        }

        CleanUpEarlierRuns(writer);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var whileRipping = Shutdown.WhileRipping(writer, stop.Cancel);

        var session = new RipSession(makeMkv, drive.Index) { Languages = plan.Languages, Profile = plan.Profile };
        try
        {
            await AnsiConsole.Progress()
                .AutoClear(false)
                .HideCompleted(false)
                .Columns(
                    new TaskDescriptionColumn { Alignment = Justify.Left },
                    new ProgressBarColumn { Width = 24 },
                    new PercentageColumn(),
                    new TimeLeftColumn(),
                    new SpinnerColumn())
                .StartAsync(async context =>
                {
                    var tasks = ticked
                        .Select(t => (Title: t, Task: context.AddTask(Markup.Escape(Label(plan, paths, t)), autoStart: false, maxValue: 100)))
                        .ToList();

                    foreach (var (title, task) in tasks)
                    {
                        if (stop.IsCancellationRequested)
                        {
                            stopped = true;
                            break;
                        }

                        task.State.Update<bool>(TimeLeftColumn.Copying, _ => false);
                        task.StartTask();
                        var progress = new Ui.Callback<RipProgress>(p =>
                        {
                            task.State.Update<bool>(TimeLeftColumn.Copying, _ => p.Copying);
                            task.State.Update<bool>(TimeLeftColumn.Waiting, _ => p.Stage == MakeMkvClient.WaitingForDriveStage);
                            task.Value = p.Fraction * 100;
                        });
                        RipOutcome outcome;
                        try
                        {
                            outcome = await session.RipAsync(
                                writer, title, paths[title], plan.ReplaceExistingFilm && title.Role == PlannedRole.Film, progress, stop.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            stopped = true;
                            task.Description = $"[yellow]stopped[/] {Markup.Escape(Label(plan, paths, title))}";
                            task.StopTask();
                            break;
                        }
                        catch (MakeMkvException e)
                        {
                            outcome = new RipOutcome(title, RipOutcomeKind.Failed, null, e.Message);
                        }

                        runLog.Save($"rip-{drive.DiscName}-title{title.Title.Index}", session.LastOutput);
                        outcomes.Add(outcome);

                        var label = Markup.Escape(Label(plan, paths, title, outcome.Path));
                        task.Description = outcome.Kind switch
                        {
                            RipOutcomeKind.Saved => $"[green]✓[/] {label}",
                            RipOutcomeKind.SavedForChecking => $"[yellow]⚠[/] {label}",
                            _ => $"[red]✗[/] {label}",
                        };
                        if (outcome.Kind != RipOutcomeKind.Failed)
                            task.Value = 100;
                        task.StopTask();
                    }
                });
        }
        finally
        {
            whileRipping.Dispose();
            writer.Dispose();
        }

        ShowSummary(plan, ticked, outcomes, stopped);
        return new RipResult(outcomes.Any(o => o.Kind == RipOutcomeKind.Failed) ? 1 : 0, outcomes, stopped);
    }

    /// <summary>
    /// Offers to delete what earlier rips of this film left in its hidden <c>.ripping</c> folder
    /// when the app couldn't clean up (force-quit, power cut). Files that changed in the last few
    /// minutes are left alone: another copy of the app may still be ripping into them.
    /// </summary>
    private static void CleanUpEarlierRuns(LibraryWriter writer)
    {
        IReadOnlyList<LeftoverRun> leftovers;
        try
        {
            leftovers = writer.FindLeftovers();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var file in leftovers.SelectMany(l => l.SetAside))
            Ui.Warning($"An earlier replace of the film didn't finish, and the old film is still set aside at {file}. Check it, and move it back if you want it.");

        var stale = leftovers.Where(l => !l.MayBeInUse).ToList();
        var files = stale.Sum(l => l.Files.Count);
        if (leftovers.Any(l => l.MayBeInUse))
            Ui.Info("Another rip of this film seems to be running (its files changed in the last few minutes), so its files are left alone.");

        if (files > 0)
        {
            Ui.Warning($"An earlier rip of this film was cut short (the app was force-quit, or the computer stopped) and left {files} unfinished file(s), {Ui.Size(stale.Sum(l => l.Bytes))}, in the film's hidden {LibraryWriter.StagingFolderName} folder.");
            if (Ui.Menu("Delete them?", [new Ui.Choice<string>("Delete the unfinished files", "delete"), new Ui.Choice<string>("Leave them", null)]) is null)
                return;
        }

        // Runs that left only empty folders are tidied without asking.
        foreach (var leftover in stale)
        {
            try
            {
                writer.DeleteLeftover(leftover);
            }
            catch (Exception e) when (e is LibraryWriteException or IOException or UnauthorizedAccessException)
            {
                Ui.Warning($"Couldn't delete {leftover.Folder}: {e.Message}");
            }
        }

        if (files > 0)
            Ui.Success($"Deleted {files} unfinished file(s).");
    }

    /// <summary>Length and file name, kept short so the progress bars have room.</summary>
    /// <summary>
    /// The time left once MakeMKV is copying the title. Before that, while it finds the drive and
    /// reads the disc's structure again (about a minute for a 4K disc, before every title), the
    /// bar stays at 0% and this says "preparing". If the drive drops out of sight (a Mac quirk),
    /// it says "waiting for drive" until it's back.
    /// </summary>
    private sealed class TimeLeftColumn : ProgressColumn
    {
        public const string Copying = "copying";
        public const string Waiting = "waiting";
        private readonly RemainingTimeColumn _timeLeft = new();

        public override IRenderable Render(RenderOptions options, ProgressTask task, TimeSpan deltaTime)
        {
            if (!task.IsStarted || task.IsFinished || task.State.Get<bool>(Copying))
                return _timeLeft.Render(options, task, deltaTime);
            return task.State.Get<bool>(Waiting) ? new Markup("[yellow]waiting for drive[/]") : new Markup("[grey]preparing[/]");
        }
    }

    private static string Label(RipPlan plan, IReadOnlyDictionary<PlannedTitle, string> paths, PlannedTitle title, string? savedPath = null)
    {
        const int maxName = 40;
        var name = Path.GetFileNameWithoutExtension(savedPath ?? paths[title]);
        if (name.Length > maxName)
            name = name[..(maxName - 1)].TrimEnd() + "…";
        return $"{Durations.Format(title.Title.Duration),7}  {name}";
    }

    private void ShowSummary(RipPlan plan, IReadOnlyList<PlannedTitle> ticked, IReadOnlyList<RipOutcome> outcomes, bool stopped)
    {
        Ui.Step(stopped ? "Stopped" : "Done");

        var table = new Table().Border(TableBorder.Rounded).BorderColor(Color.Grey)
            .AddColumn(new TableColumn("#").RightAligned())
            .AddColumn("Result");

        foreach (var title in ticked)
        {
            var outcome = outcomes.FirstOrDefault(o => o.Title == title);
            var path = outcome?.Path is { } saved ? Markup.Escape(Path.GetRelativePath(plan.MovieFolder, saved)) : "";
            var message = outcome?.Message is { } text ? $"\n[grey]{Markup.Escape(text)}[/]" : "";
            var result = outcome?.Kind switch
            {
                RipOutcomeKind.Saved => $"[green]✓[/] {path}{message}",
                RipOutcomeKind.SavedForChecking => $"[yellow]⚠[/] {path}{message}",
                RipOutcomeKind.Failed => $"[red]✗ Not saved[/]{message}",
                _ => "[grey]· Not ripped[/]",
            };
            table.AddRow(new Text(title.Title.Index.ToString()), new Markup(result));
        }

        AnsiConsole.Write(table);

        var savedCount = outcomes.Count(o => o.Kind != RipOutcomeKind.Failed);
        Ui.Success($"Saved {savedCount} file{(savedCount == 1 ? "" : "s")} in {plan.MovieFolder}");
        if (outcomes.Any(o => o.Kind == RipOutcomeKind.Failed))
            Ui.Info($"MakeMKV's output for each title is in {runLog.Directory}");
        if (outcomes.Any(o => o.Kind == RipOutcomeKind.Failed) || stopped)
            Ui.Info("Run the app again to rip what's missing: titles already saved are unticked automatically.");
    }
}
