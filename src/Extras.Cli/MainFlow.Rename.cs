using Extras.Core;
using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Paths;
using Extras.Core.Planning;
using Extras.Core.Renaming;
using Extras.Core.Ripping;
using Extras.Core.Settings;
using Extras.Core.TheDiscDb;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// Naming files ripped earlier with the MakeMKV app (<c>discern --rename</c>, or R at the start):
/// pick their folder, find the film (TheDiscDB by the files' lengths and sizes, or dvdcompare),
/// review the same checklist as for a disc, then move the ticked files into the film's folder
/// under their new names. Unticked files stay where they are.
/// </summary>
internal sealed partial class MainFlow
{
    private async Task<int> RenameAsync(AppSettings settings, string library, CancellationToken cancellationToken)
    {
        var files = await PickRippedFolderAsync(cancellationToken);
        if (files is null)
            return 0;

        var (film, match) = await IdentifyFilesAsync(settings, files, cancellationToken);
        if (film is null || match is null)
            return 0;

        var plan = RipPlan.Create(match, Path.Combine(library, FileNamer.MovieFolderName(film)), settings.MediaServerProfile);
        plan.FromFiles = true;
        ReportAlreadySaved(plan, plan.UntickAlreadySaved());

        bool copy;
        while (true)
        {
            if (!Review(settings, plan))
                return 0;
            if (!ResolveFilmAlreadySaved(plan))
                continue;
            if (!ConfirmRip(plan))
                continue;

            copy = !Volumes.Same(files.Folder, plan.MovieFolder);
            if (CheckMoveDestination(plan, files, copy) is not { } go)
                return 0;
            if (go)
                break;
        }

        return await MoveFilesAsync(files, plan, copy, cancellationToken);
    }

    /// <summary>Asks for the folder of MKVs, reads them, and says what was found. Null if the user gives up.</summary>
    private static async Task<RippedFolder?> PickRippedFolderAsync(CancellationToken cancellationToken)
    {
        var start = new[] { "Movies", "Videos" }.Select(n => Path.Combine(AppPaths.HomeDirectory, n)).FirstOrDefault(Directory.Exists) ?? AppPaths.HomeDirectory;
        while (true)
        {
            Ui.Step("Files you've already ripped");
            Ui.Info("Choose the folder the MakeMKV app saved the disc's files in. Discern names them, then moves them into your library.");

            var picked = Ui.ChooseFolder("Choose the folder with the MKV files", start);
            if (picked is null)
            {
                Ui.Info("No folder chosen.");
                return null;
            }

            start = picked;
            RippedFolder? files = null;
            try
            {
                files = await AnsiConsole.Status().StartAsync("Reading the files' lengths…", _ => Task.Run(() => RippedFolder.Read(picked), cancellationToken));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Ui.Error($"Couldn't read {picked}: {e.Message}");
            }

            if (files is not null)
            {
                if (files.Count == 0)
                    Ui.Warning($"There are no MKV files in {picked}.");
                else
                    Ui.Success($"Found {files.Count} MKV file{(files.Count == 1 ? "" : "s")}, {Ui.Size(files.TotalBytes)}, in {picked}");

                if (files.Unreadable.Count > 0)
                {
                    var names = string.Join(", ", files.Unreadable.Take(5).Select(f => f.Name)) + (files.Unreadable.Count > 5 ? ", …" : "");
                    Ui.Warning(files.Unreadable.Count == 1
                        ? $"Couldn't read the length of {names}, so it's left where it is."
                        : $"Couldn't read the length of {files.Unreadable.Count} files, so they're left where they are: {names}.");
                }

                if (files.Files.Count > 0)
                {
                    var next = Ui.Menu("What now?", [
                        new Ui.Choice<string>(files.Files.Count == 1 ? "Name this file" : $"Name these {files.Files.Count} files", "go"),
                        new Ui.Choice<string>("Choose a different folder", "again"),
                        new Ui.Choice<string>("Quit", null),
                    ]);
                    if (next == "go")
                        return files;
                    if (next is null)
                        return null;
                    continue;
                }
            }

            if (Ui.Menu("What now?", [new Ui.Choice<string>("Choose a different folder", "again"), new Ui.Choice<string>("Quit", null)]) is null)
                return null;
        }
    }

    /// <summary>
    /// The film, and what each file is: from TheDiscDB if one of its discs lines up with the files,
    /// otherwise from the film's edition on dvdcompare, as for a disc. TheDiscDB is searched by the
    /// folder's name first, and again by the film's name once it's picked on dvdcompare.
    /// </summary>
    private async Task<(FilmTitle? Film, MatchResult? Match)> IdentifyFilesAsync(AppSettings settings, RippedFolder files, CancellationToken cancellationToken)
    {
        var tolerance = settings.MatchTolerance;
        var search = DiscLabel.ToSearchText(files.Name);
        var searched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var declined = false;

        if (search is not null)
        {
            searched.Add(search);
            switch (await OfferTheDiscDbAsync(files, search, year: null, tolerance, cancellationToken))
            {
                case { Known: { } known, Match: { } match }:
                    return (known.Film, match);
                case { Declined: true }:
                    declined = true;
                    break;
            }
        }

        while (true)
        {
            if (await FindFilmAsync(search, cancellationToken) is not { } chosen)
                return (null, null);

            if (!declined && searched.Add(chosen.Film.Name))
            {
                switch (await OfferTheDiscDbAsync(files, chosen.Film.Name, chosen.Film.Year, tolerance, cancellationToken))
                {
                    case { Known: { } known, Match: { } match }:
                        return (known.Film, match);
                    case { Declined: true }:
                        declined = true;
                        break;
                }
            }

            var release = chosen.Href is null ? NoListing : await PickReleaseAsync(chosen, files.Disc, tolerance, cancellationToken);
            if (release is null)
                return (null, null);
            if (!ReferenceEquals(release, BackToSearch))
                return (chosen.Film, TitleMatcher.Match(files.Disc, release, tolerance));
        }
    }

    /// <summary>What TheDiscDB offered for the files: a disc and its names, or nothing; <paramref name="Declined"/> if the user chose dvdcompare instead.</summary>
    private sealed record FilesLookup(KnownDisc? Known, MatchResult? Match, bool Declined);

    /// <summary>
    /// Searches TheDiscDB for films named like <paramref name="title"/> and, if one of their discs
    /// lines up with the files by length and size, offers its names. Quiet when nothing lines up.
    /// </summary>
    private async Task<FilesLookup> OfferTheDiscDbAsync(RippedFolder files, string title, int? year, TimeSpan tolerance, CancellationToken cancellationToken)
    {
        IReadOnlyList<KnownDisc> discs;
        try
        {
            discs = await AnsiConsole.Status().StartAsync("Looking for these files on TheDiscDB…", async _ =>
            {
                // A label loses punctuation ("E T The Extra Terrestrial"), so TheDiscDB, which looks
                // for the words as typed, may find nothing; its longest word usually finds the film.
                var found = await theDiscDb.SearchAsync(title, cancellationToken);
                var longest = title.Split(' ', StringSplitOptions.RemoveEmptyEntries).MaxBy(w => w.Length);
                if (found.Count == 0 && longest is { Length: >= 5 } && longest != title)
                    found = await theDiscDb.SearchAsync(longest, cancellationToken);
                return found;
            });
        }
        catch (TheDiscDbException e)
        {
            Ui.Info($"{e.Message} You'll find the film on dvdcompare.net instead.");
            return new FilesLookup(null, null, false);
        }

        var candidates = discs.Where(d => !d.IsSeries && (year is null || d.Film.Year is null || d.Film.Year == year));
        var matches = TheDiscDbMatcher.MatchFiles(files.Disc, candidates, tolerance);
        if (matches.Count == 0)
            return new FilesLookup(null, null, false);

        var (known, match) = matches[0];
        var named = match.Titles.Count(t => t.Role is TitleRole.Film or TitleRole.Version or TitleRole.Extra);
        Ui.Step("Found on TheDiscDB");
        Ui.Success($"{known.Film.DisplayName} · {known.Describe}");
        Ui.Info($"These files line up with that disc's titles by length and size, so TheDiscDB names {named} of the {files.Files.Count} files"
                + (match.Titles.Any(t => t.Role == TitleRole.Film) ? ", the film included." : "."));
        Ui.Keys($"Press {Ui.Key("Enter")} to use its names, {Ui.Key("D")} to find the film on dvdcompare.net instead, or {Ui.Key("Q")} to quit.");
        return Ui.WaitForEnterOr(ConsoleKey.D) ? new FilesLookup(null, null, true) : new FilesLookup(known, match, false);
    }

    /// <summary>
    /// Before moving: checks the film's folder can be reached, and, when the files are on another
    /// drive or share and so are copied, says so, how much, and whether it fits. True to move,
    /// false to go back to the list, null to quit.
    /// </summary>
    private static bool? CheckMoveDestination(RipPlan plan, RippedFolder files, bool copy)
    {
        var needed = copy ? plan.TickedBytes : 0;
        while (true)
        {
            var report = Destination.Check(plan.MovieFolder, needed);
            if (!report.Reachable)
            {
                Ui.Warning($"Can't reach {LibraryFolderOf(plan)}");
                Ui.Info("If it's on your NAS, connect the share (in Finder or File Explorer), then choose Try again.");
                switch (Ui.Menu("What now?", [
                            new Ui.Choice<string>("Try again", "retry"),
                            new Ui.Choice<string>("← Back to the list", "back"),
                            new Ui.Choice<string>("Quit", "quit"),
                        ]))
                {
                    case "back":
                        return false;
                    case "quit":
                        return null;
                    default:
                        continue;
                }
            }

            if (!copy)
            {
                Ui.Success("The files are on the same drive as your library, so moving them is instant.");
                return true;
            }

            Ui.Warning($"The files are on a different drive from your library, so they're copied there ({Ui.Size(needed)}), which can take a while.");
            Ui.Info($"Each file is deleted from {files.Folder} only once its copy is complete. Stopping part way leaves that file where it was.");
            var free = Ui.Size(report.BytesFree ?? 0);
            switch (report.Space)
            {
                case SpaceVerdict.Fits:
                    Ui.Success($"There's room: {free} free.");
                    break;
                case SpaceVerdict.Unknown:
                    Ui.Info($"Couldn't check how much space is free there, so make sure there's room for {Ui.Size(needed)}.");
                    break;
                case SpaceVerdict.Tight:
                    Ui.Warning($"It may not fit: there's {free} free in {report.Folder}.");
                    break;
                default:
                    Ui.Warning($"Not enough space: there's only {free} free in {report.Folder}.");
                    break;
            }

            return Ui.Menu("Copy them?", [
                new Ui.Choice<string>($"Copy them ({Ui.Size(needed)})", "copy"),
                new Ui.Choice<string>("← Back to the list", "back"),
            ]) == "copy";
        }
    }

    /// <summary>Moves the ticked files into place, one at a time, with a progress bar each when they're copied.</summary>
    private async Task<int> MoveFilesAsync(RippedFolder files, RipPlan plan, bool copy, CancellationToken cancellationToken)
    {
        Ui.Step(copy ? "Copying the files" : "Moving the files", ctrlC: "stop");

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

        CleanUpEarlierRuns(writer);

        using var awake = copy ? KeepAwake.Start() : null;
        if (copy)
            Ui.Info("Press Ctrl+C to stop. The file being copied stays where it was; files already copied are kept."
                    + (awake is { Active: true } ? " The computer won't go to sleep until it's done." : ""));

        var paths = plan.Paths();
        var tally = new RipTally(plan.Ticked.OrderBy(t => t.Title.Index).ToList());
        var session = new MoveSession(files, copy) { Profile = plan.Profile };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var whileMoving = Shutdown.WhileRipping(writer, stop.Cancel);
        try
        {
            if (copy)
                await CopyTitlesAsync(session, writer, plan, paths, tally, stop.Token);
            else
                foreach (var title in tally.Titles)
                {
                    var outcome = session.Move(writer, title, paths[title], plan.ReplaceExistingFilm && title.Role == PlannedRole.Film);
                    tally.Record(outcome);
                    ShowMoved(plan, files, outcome);
                }
        }
        finally
        {
            whileMoving.Dispose();
            writer.Dispose();
        }

        ShowMoveSummary(files, plan, tally, stop.IsCancellationRequested);
        return tally.Failed.Count > 0 ? 1 : 0;
    }

    private static async Task CopyTitlesAsync(
        MoveSession session, LibraryWriter writer, RipPlan plan, IReadOnlyDictionary<PlannedTitle, string> paths, RipTally tally, CancellationToken stop)
    {
        // Its last frame stays on screen but isn't kept, so steps aren't drawn again after this.
        Screen.Current?.Freeze();
        await AnsiConsole.Progress()
            .AutoClear(false)
            .HideCompleted(false)
            .Columns(
                new TaskDescriptionColumn { Alignment = Justify.Left },
                new ProgressBarColumn { Width = 24 },
                new PercentageColumn(),
                new DownloadedColumn(),
                new RemainingTimeColumn(),
                new SpinnerColumn())
            .StartAsync(async context =>
            {
                var tasks = tally.Titles
                    .Select(t => (Title: t, Task: context.AddTask(Markup.Escape(MoveLabel(paths[t])), autoStart: false, maxValue: Math.Max(1, t.Title.SizeBytes))))
                    .ToList();

                foreach (var (title, task) in tasks)
                {
                    if (stop.IsCancellationRequested)
                        break;

                    task.StartTask();
                    var progress = new Ui.Callback<long>(bytes => task.Value = bytes);
                    RipOutcome outcome;
                    try
                    {
                        outcome = await Task.Run(() => session.Move(
                            writer, title, paths[title], plan.ReplaceExistingFilm && title.Role == PlannedRole.Film, progress, stop), CancellationToken.None);
                    }
                    catch (OperationCanceledException)
                    {
                        task.Description = $"[yellow]stopped[/] {Markup.Escape(MoveLabel(paths[title]))}";
                        task.StopTask();
                        break;
                    }

                    tally.Record(outcome);
                    var label = Markup.Escape(MoveLabel(outcome.Path ?? paths[title]));
                    task.Description = outcome.Kind == RipOutcomeKind.Failed ? $"[red]✗[/] {label}" : $"[green]✓[/] {label}";
                    if (outcome.Kind != RipOutcomeKind.Failed)
                        task.Value = task.MaxValue;
                    task.StopTask();
                }
            });
    }

    /// <summary>The file's new name, kept short so the progress bars have room.</summary>
    private static string MoveLabel(string path)
    {
        const int maxName = 40;
        var name = Path.GetFileNameWithoutExtension(path);
        return name.Length > maxName ? name[..(maxName - 1)].TrimEnd() + "…" : name;
    }

    private static void ShowMoved(RipPlan plan, RippedFolder files, RipOutcome outcome)
    {
        var from = files.FileFor(outcome.Title.Title).Name;
        if (outcome.Kind == RipOutcomeKind.Failed)
            Ui.Error($"{from}: {outcome.Message}");
        else
            Ui.Success($"{from}  →  {Path.GetRelativePath(plan.MovieFolder, outcome.Path!)}");
    }

    /// <summary>What was moved where, and what's still in the old folder and why.</summary>
    private static void ShowMoveSummary(RippedFolder files, RipPlan plan, RipTally tally, bool stopped)
    {
        Ui.Step(stopped ? "Stopped" : "Done", ctrlC: null);

        var table = new Table().Border(TableBorder.Rounded).BorderStyle(Theme.MutedStyle)
            .AddColumn("File")
            .AddColumn("Result");

        var left = 0;
        foreach (var file in files.Files)
        {
            var title = plan.Titles.First(t => t.Title.Index == file.Title.Index);
            var outcome = tally.OutcomeOf(title);
            var message = outcome?.Message is { } text ? $"\n[grey50]{Markup.Escape(text)}[/]" : "";
            string result;
            if (outcome is { Kind: not RipOutcomeKind.Failed, Path: { } path })
            {
                result = $"[green]✓[/] {Markup.Escape(Path.GetRelativePath(plan.MovieFolder, path))}{message}";
            }
            else
            {
                left++;
                result = outcome is not null ? $"[red]✗ Left where it is[/]{message}"
                    : title.Ticked ? "[grey50]· Left where it is: stopped before it[/]"
                    : title.AlreadySaved ? "[grey50]· Left where it is: already saved in the library[/]"
                    : "[grey50]· Left where it is: not ticked[/]";
            }

            table.AddRow(new Text(file.Name), new Markup(result));
        }

        foreach (var file in files.Unreadable)
        {
            left++;
            table.AddRow(new Text(file.Name), new Markup("[grey50]· Left where it is: its length couldn't be read[/]"));
        }

        AnsiConsole.Write(table);

        var moved = tally.SavedCount;
        Ui.Success($"Moved {moved} file{(moved == 1 ? "" : "s")} to {plan.MovieFolder}");
        if (left > 0)
            Ui.Info($"{left} file{(left == 1 ? " is" : "s are")} still in {files.Folder}.");

        // Hidden files (.DS_Store and the like) don't count; the folder itself is never deleted.
        try
        {
            if (Directory.Exists(files.Folder) && Directory.EnumerateFileSystemEntries(files.Folder).All(e => Path.GetFileName(e).StartsWith('.')))
                Ui.Info($"{files.Folder} has nothing left in it now, so you can delete it if you like.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
