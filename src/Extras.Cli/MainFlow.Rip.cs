using Extras.Core;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Ripping;
using Spectre.Console;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>Rips the ticked titles in disc order, then shows what was saved.</summary>
    private async Task<int> RipAsync(MakeMkvClient makeMkv, OpticalDrive drive, RipPlan plan, CancellationToken cancellationToken)
    {
        Ui.Step("Ripping");
        Ui.Info("Press Ctrl+C to stop. The title being ripped is abandoned; finished files are kept.");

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
            return 1;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ConsoleCancelEventHandler onCtrlC = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += onCtrlC;

        var session = new RipSession(makeMkv, drive.Index);
        try
        {
            await AnsiConsole.Progress()
                .AutoClear(false)
                .HideCompleted(false)
                .Columns(
                    new TaskDescriptionColumn { Alignment = Justify.Left },
                    new ProgressBarColumn { Width = 24 },
                    new PercentageColumn(),
                    new RemainingTimeColumn(),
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

                        task.StartTask();
                        var progress = new Ui.Callback<RipProgress>(p => task.Value = p.Fraction * 100);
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
            Console.CancelKeyPress -= onCtrlC;
            writer.Dispose();
        }

        ShowSummary(plan, ticked, outcomes, stopped);
        return outcomes.Any(o => o.Kind == RipOutcomeKind.Failed) ? 1 : 0;
    }

    /// <summary>Length and file name, kept short so the progress bars have room.</summary>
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
