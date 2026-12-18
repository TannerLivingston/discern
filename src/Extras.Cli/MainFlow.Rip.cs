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

    /// <summary>How long the rip took, for the summary.</summary>
    private readonly System.Diagnostics.Stopwatch _ripTime = new();

    /// <summary>Where ripping paused: the title it was about to rip, and why.</summary>
    private sealed record Pause(PlannedTitle Title, DestinationReport Report);

    /// <summary>
    /// Rips the ticked titles in disc order, then shows what was saved. If the film's folder can't
    /// be reached before a title, or the title won't fit, it pauses to ask. Titles that fail can be
    /// tried again at the end.
    /// </summary>
    private async Task<RipResult> RipAsync(MakeMkvClient makeMkv, OpticalDrive drive, RipPlan plan, CancellationToken cancellationToken)
    {
        Ui.Step("Ripping", Ui.Stage.Rip, ctrlC: "stop");
        using var awake = KeepAwake.Start();
        Ui.Info("Press Ctrl+C to stop. The title being ripped is abandoned; finished files are kept."
                + (awake.Active ? " The computer won't go to sleep until it's done." : ""));

        var paths = plan.Paths();
        var tally = new RipTally(plan.Ticked.OrderBy(t => t.Title.Index).ToList());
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
        _ripTime.Restart();

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var whileRipping = Shutdown.WhileRipping(writer, stop.Cancel);

        var session = new RipSession(makeMkv, drive.Index) { Languages = plan.Languages, Profile = plan.Profile };
        try
        {
            // Questions can't be asked while the progress bars are showing, so they come between
            // rounds of ripping. Ctrl+C at a question stops once it's answered.
            IReadOnlyList<PlannedTitle> queue = tally.Titles;
            while (queue.Count > 0 && !stop.IsCancellationRequested)
            {
                var pause = await RipTitlesAsync(session, writer, drive, plan, paths, queue, tally, stop.Token);
                if (stop.IsCancellationRequested)
                    break;

                if (pause is null)
                {
                    queue = OfferRetry(plan, paths, tally) ? tally.Failed : [];
                    continue;
                }

                var choice = AskWhilePaused(plan, paths, pause);
                if (choice == "stop")
                    stop.Cancel();
                if (choice == "skip")
                    tally.Skip(pause.Title);
                queue = queue.SkipWhile(t => t != pause.Title).Skip(choice == "skip" ? 1 : 0).ToList();
            }

            stopped = stop.IsCancellationRequested;
        }
        finally
        {
            whileRipping.Dispose();
            writer.Dispose();
        }

        ShowSummary(plan, tally, stopped);
        return new RipResult(tally.Failed.Count > 0 ? 1 : 0, tally.Outcomes, stopped);
    }

    /// <summary>
    /// Rips <paramref name="titles"/> in order, with a progress bar each, and records each try in
    /// <paramref name="tally"/>. Before each title it checks the film's folder can still be
    /// reached and has room for it; if not, it stops there and returns the reason.
    /// </summary>
    private async Task<Pause?> RipTitlesAsync(
        RipSession session,
        LibraryWriter writer,
        OpticalDrive drive,
        RipPlan plan,
        IReadOnlyDictionary<PlannedTitle, string> paths,
        IReadOnlyList<PlannedTitle> titles,
        RipTally tally,
        CancellationToken stop)
    {
        Pause? pause = null;
        // Its last frame stays on screen but isn't kept, so steps aren't drawn again after this.
        Screen.Current?.Freeze();
        await AnsiConsole.Progress()
            .AutoClear(false)
            .HideCompleted(false)
            .Columns(RipColumns())
            .UseRenderHook(RipHeader(titles))
            .StartAsync(async context =>
            {
                var tasks = titles
                    .Select(t => (Title: t, Task: context.AddTask($"[grey50]·[/] {Markup.Escape(Label(plan, paths, t))}", autoStart: false, maxValue: 100)))
                    .ToList();

                foreach (var (title, task) in tasks)
                {
                    if (stop.IsCancellationRequested)
                        break;

                    // A NAS share that has dropped would make MakeMKV fail part way; a full one too.
                    var report = Destination.Check(writer.MovieFolder, Destination.BytesNeeded([title.Title], plan.Languages));
                    if (!report.Reachable || report.Space == SpaceVerdict.TooSmall)
                    {
                        task.Description = $"[yellow bold]![/] [yellow]paused[/] {Markup.Escape(Label(plan, paths, title))}";
                        pause = new Pause(title, report);
                        break;
                    }

                    task.State.Update<bool>(TimeLeftColumn.Copying, _ => false);
                    task.StartTask();
                    task.Description = $"[{Theme.Accent} bold]›[/] {Markup.Escape(Label(plan, paths, title))}";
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
                            writer, title, paths[title], plan.ReplaceExistingFilm && title.Role == PlannedRole.Film, progress, stop);
                    }
                    catch (OperationCanceledException)
                    {
                        task.Description = $"[yellow bold]![/] [yellow]stopped[/] {Markup.Escape(Label(plan, paths, title))}";
                        task.StopTask();
                        break;
                    }
                    catch (MakeMkvException e)
                    {
                        outcome = new RipOutcome(title, RipOutcomeKind.Failed, null, e.Message);
                    }

                    runLog.Save($"rip-{drive.DiscName}-title{title.Title.Index}", session.LastOutput);
                    tally.Record(outcome);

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

        return pause;
    }

    /// <summary>
    /// Ripping paused before a title because the film's folder can't be reached or the title won't
    /// fit. Returns "retry", "skip" or "stop".
    /// </summary>
    private static string AskWhilePaused(RipPlan plan, IReadOnlyDictionary<PlannedTitle, string> paths, Pause pause)
    {
        var name = Path.GetFileNameWithoutExtension(paths[pause.Title]);
        var report = pause.Report;
        if (!report.Reachable)
        {
            Ui.Warning($"Paused before \"{name}\": can't reach {LibraryFolderOf(plan)}. If it's on a NAS or an external drive, it may have disconnected.");
            Ui.Info("Connect it again, then choose Try again.");
        }
        else
        {
            Ui.Warning($"Paused before \"{name}\": it needs about {Ui.Size(report.BytesNeeded)}, and there's only {Ui.Size(report.BytesFree ?? 0)} free.");
            Ui.Info("Free up some space there, then choose Try again. Or skip it: smaller titles may still fit.");
        }

        return Ui.Menu("What now?", [
            new Ui.Choice<string>("Try again", "retry"),
            new Ui.Choice<string>("Skip this title", "skip"),
            new Ui.Choice<string>("Stop ripping", "stop"),
        ])!;
    }

    /// <summary>
    /// Lists the titles that weren't saved, with MakeMKV's reason, and offers to rip them again.
    /// Returns true to try again. Titles already saved are never ripped again.
    /// </summary>
    private static bool OfferRetry(RipPlan plan, IReadOnlyDictionary<PlannedTitle, string> paths, RipTally tally)
    {
        var failed = tally.Failed;
        if (failed.Count == 0)
            return false;

        AnsiConsole.WriteLine();
        Ui.Warning(failed.Count == 1 ? "1 title wasn't saved:" : $"{failed.Count} titles weren't saved:");
        foreach (var title in failed)
        {
            var reason = tally.OutcomeOf(title)?.Message is { } message ? $": [grey50]{Markup.Escape(message)}[/]" : "";
            AnsiConsole.MarkupLine($"  #{title.Title.Index} {Markup.Escape(Path.GetFileNameWithoutExtension(paths[title]))}{reason}");
        }

        return Ui.Menu("Try again?", [
            new Ui.Choice<string>(failed.Count == 1 ? "Try it again" : "Try them again", "retry"),
            new Ui.Choice<string>(failed.Count == 1 ? "Leave it" : "Leave them", null),
        ]) == "retry";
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
            Ui.Warning($"An earlier run stopped part way and left a file set aside at {file}. It's either an old film that was being replaced or a file that was being moved in. Check it, and move it back if you want it.");

        var stale = leftovers.Where(l => !l.MayBeInUse).ToList();
        var files = stale.Sum(l => l.Files.Count);
        if (leftovers.Any(l => l.MayBeInUse))
            Ui.Info("Another rip of this film seems to be running (its files changed in the last few minutes), so its files are left alone.");

        if (files > 0)
        {
            Ui.Warning($"An earlier rip of this film was cut short (Discern was force-quit, or the computer stopped) and left {files} unfinished file{(files == 1 ? "" : "s")}, {Ui.Size(stale.Sum(l => l.Bytes))}, in the film's hidden {LibraryWriter.StagingFolderName} folder.");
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
            Ui.Success($"Deleted {files} unfinished file{(files == 1 ? "" : "s")}.");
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
            return task.State.Get<bool>(Waiting) ? new Markup("[yellow]waiting for drive[/]") : new Markup("[grey50]preparing[/]");
        }
    }

    /// <summary>The rip's progress columns, in Discern's colours; the bar is shorter in a narrow window.</summary>
    private static ProgressColumn[] RipColumns() =>
    [
        new TaskDescriptionColumn { Alignment = Justify.Left },
        Ui.Bar(AnsiConsole.Profile.Width >= 110 ? 30 : 14),
        new PercentageColumn { Style = new Style(decoration: Decoration.Bold), CompletedStyle = Style.Parse(Theme.Ok) },
        new TimeLeftColumn(),
        new SpinnerColumn(Spinner.Known.Dots) { Style = Theme.AccentStyle, CompletedText = " " },
    ];

    /// <summary>
    /// A line above the progress bars for the whole round: which title is going, and how much of
    /// the disc has been read, e.g. "Title 3 of 6 · 34.2 GB of 71.4 GB read (48%)".
    /// </summary>
    private static Func<IRenderable, IReadOnlyList<ProgressTask>, IRenderable> RipHeader(IReadOnlyList<PlannedTitle> titles) => (bars, tasks) =>
    {
        if (tasks.Count != titles.Count || titles.Count < 2)
            return bars;
        var total = titles.Sum(t => t.Title.SizeBytes);
        var read = (long)tasks.Select((task, i) => task.Percentage / 100 * titles[i].Title.SizeBytes).Sum();
        var current = tasks.Count(t => t.IsStarted);
        var percent = total > 0 ? read * 100 / total : 0;
        return new Rows(
            new Markup($"[bold]Title {Math.Max(current, 1)} of {titles.Count}[/] [{Theme.Muted}]·[/] {Ui.Size(read)} of {Ui.Size(total)} read [{Theme.Muted}]({percent}%)[/]"),
            bars);
    };

    private static string Label(RipPlan plan, IReadOnlyDictionary<PlannedTitle, string> paths, PlannedTitle title, string? savedPath = null)
    {
        const int maxName = 40;
        var name = Path.GetFileNameWithoutExtension(savedPath ?? paths[title]);
        if (name.Length > maxName)
            name = name[..(maxName - 1)].TrimEnd() + "…";
        return $"{Durations.Format(title.Title.Duration),7}  {name}";
    }

    private void ShowSummary(RipPlan plan, RipTally tally, bool stopped)
    {
        Ui.Step(stopped ? "Stopped" : "Done", ctrlC: null);
        _ripTime.Stop();

        var list = new Grid()
            .AddColumn(new GridColumn().NoWrap().Padding(0, 0, 1, 0))
            .AddColumn(new GridColumn().NoWrap().RightAligned().Padding(0, 0, 1, 0))
            .AddColumn(new GridColumn().Padding(0, 0, 0, 0));
        foreach (var title in tally.Titles)
        {
            var outcome = tally.OutcomeOf(title);
            var path = outcome?.Path is { } saved ? Theme.PathMarkup(Path.GetRelativePath(plan.MovieFolder, saved), boldLeaf: false) : "";
            var message = outcome?.Message is { } text ? $"\n[grey50]{Markup.Escape(text)}[/]" : "";
            var (mark, result) = outcome?.Kind switch
            {
                RipOutcomeKind.Saved => ($"[{Theme.Ok} bold]✓[/]", $"{path}{message}"),
                RipOutcomeKind.SavedForChecking => ($"[{Theme.Warn} bold]⚠[/]", $"{path}{message}"),
                RipOutcomeKind.Failed => ($"[{Theme.Bad} bold]✗[/]", $"[bold]Not saved[/]{message}"),
                _ when tally.WasSkipped(title) => ("[grey50]·[/]", "[grey50]Skipped[/]"),
                _ => ("[grey50]·[/]", "[grey50]Not ripped[/]"),
            };
            list.AddRow(new Markup(mark), new Markup($"[grey50]#{title.Title.Index}[/]"), new Markup(result));
        }

        var savedCount = tally.SavedCount;
        var failed = tally.Failed.Count > 0;
        var total = tally.Titles.Count;
        var (color, header) = (savedCount, failed || stopped || savedCount < total) switch
        {
            (0, _) => (Theme.Bad, $"[{Theme.Bad} bold]✗[/] [bold]Nothing saved[/]"),
            (_, false) => (Theme.Ok, $"[{Theme.Ok} bold]✓[/] [bold]Saved {savedCount} file{(savedCount == 1 ? "" : "s")}[/]"),
            _ => (Theme.Warn, $"[{Theme.Warn} bold]⚠[/] [bold]Saved {savedCount} of {total} titles[/]"),
        };

        var facts = new List<string>();
        if (SavedBytes(tally) is > 0 and var bytes)
            facts.Add(Ui.Size(bytes));
        if (_ripTime.Elapsed > TimeSpan.Zero)
            facts.Add(facts.Count > 0 ? $"in {Durations.Format(_ripTime.Elapsed)}" : $"Took {Durations.Format(_ripTime.Elapsed)}");
        var where = $"Saved in {Theme.PathMarkup(plan.MovieFolder)}";
        AnsiConsole.Write(Widgets.Card(
            new Rows(new Markup(where), new Text(""), list, new Text(""), new Markup($"[bold]{Markup.Escape(string.Join(" ", facts))}[/]")),
            header, color));

        if (failed)
            Ui.Info($"MakeMKV's output for each title is in {runLog.Directory}");
        if (failed || stopped || tally.Titles.Any(tally.WasSkipped))
            Ui.Info("Run Discern again to rip what's missing: titles already saved are unticked automatically.");
    }

    /// <summary>The size of the files saved, read from the files themselves (leaving languages out makes them smaller than the disc says).</summary>
    private static long SavedBytes(RipTally tally)
    {
        long bytes = 0;
        foreach (var path in tally.Outcomes.Where(o => o.Kind != RipOutcomeKind.Failed).Select(o => o.Path).OfType<string>())
        {
            try
            {
                bytes += new FileInfo(path).Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A share that dropped after the rip: the size is just left out.
            }
        }

        return bytes;
    }
}
