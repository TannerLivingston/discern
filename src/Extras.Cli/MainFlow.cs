using Extras.Core.Diagnostics;
using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Paths;
using Extras.Core.Planning;
using Extras.Core.Ripping;
using Extras.Core.Settings;
using Extras.Core.TheDiscDb;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// The guided flow: library folder, disc, then the names of the disc's titles (from TheDiscDB
/// if it knows this disc, otherwise from the film's edition on dvdcompare), the checklist of
/// titles, then ripping. The disc is read in the background meanwhile.
/// </summary>
internal sealed partial class MainFlow(SettingsStore settingsStore, TheDiscDbClient theDiscDb, DvdCompareClient dvdCompare, RunLog runLog, Updates updates)
{
    /// <summary>Set when Discern updated itself from the start screen, so it ends there.</summary>
    private bool _updated;

    /// <summary>Set for <c>--rename</c>, or when R was pressed at the start: name files ripped earlier instead of a disc.</summary>
    private bool _renaming;

    /// <param name="rename">Start with files ripped earlier (<c>--rename</c>) rather than a disc.</param>
    public async Task<int> RunAsync(CancellationToken cancellationToken, bool rename = false)
    {
        var settings = settingsStore.Load();
        _renaming = rename;

        var library = ChooseLibrary(settings);
        if (library is null)
            return _updated ? 0 : 1;
        if (_renaming)
            return await RenameAsync(settings, library, cancellationToken);

        var makeMkvPath = MakeMkvLocator.Find(settings.MakeMkvPath);
        if (makeMkvPath is null)
        {
            Ui.Problem(OperatingSystem.IsLinux()
                    ? "Can't find MakeMKV. Where to get it on Linux: https://github.com/TannerLivingston/discern/blob/main/docs/linux.md. Then run this again."
                    : "Can't find MakeMKV. Install it from makemkv.com, then run this again.",
                $"If it's installed somewhere unusual, set \"MakeMkvPath\" in {settingsStore.FilePath}.");
            return 1;
        }

        var makeMkv = new MakeMkvClient(new MakeMkvProcessRunner(makeMkvPath), settings.MinLengthSeconds) { ProfileFolder = AppPaths.CacheDirectory };
        var drive = await FindDiscAsync(makeMkv, cancellationToken);
        if (drive is null)
            return 0;

        using var scan = new BackgroundScan(makeMkv, drive, cancellationToken);

        DiscInfo? disc = null;
        FilmTitle? film = null;
        MatchResult? match = null;

        // TheDiscDB first: if it knows this exact disc, it names every title.
        var lookup = await LookUpDiscAsync(drive, cancellationToken, tvLibrary: settings.CurrentKind == LibraryKind.TvShows);
        if (IsTvDisc(settings, library, lookup))
            return await RunTvAsync(settings, library, makeMkv, drive, scan, lookup, cancellationToken);
        WarnIfFilmInTvLibrary(settings, library, lookup);

        if (lookup.Known is { } known)
        {
            disc = await WaitForScanAsync(scan, drive);
            if (disc is null)
                return 1;

            match = TheDiscDbMatcher.Match(disc, known, TimeSpan.FromSeconds(makeMkv.MinLengthSeconds), settings.MatchTolerance);
            if (match is null)
                Ui.Warning("TheDiscDB's entry doesn't line up with what MakeMKV found on this disc, so you'll find the film on dvdcompare.net instead.");
            else
                film = known.Film;
        }

        if (match is null)
        {
            if (!scan.Task.IsCompleted)
                Ui.Info("Reading the disc in the background while you find the film.");

            // Film, then edition; the edition list can send the user back to pick another film.
            ChosenFilm chosen;
            DvdRelease? release;
            while (true)
            {
                if (await FindFilmAsync(DiscLabel.ToSearchText(drive.DiscName), cancellationToken) is not { } found)
                    return 0;
                chosen = found;

                disc ??= await WaitForScanAsync(scan, drive);
                if (disc is null)
                    return 1;

                release = chosen.Href is null ? NoListing : await PickReleaseAsync(chosen, disc, settings.MatchTolerance, cancellationToken);
                if (release is null)
                    return 0;
                if (!ReferenceEquals(release, BackToSearch))
                    break;
            }

            match = TitleMatcher.Match(disc, release, settings.MatchTolerance);
            film = chosen.Film;
        }

        var plan = RipPlan.Create(match, Path.Combine(library, FileNamer.MovieFolderName(film!)), settings.MediaServerProfile);
        plan.Languages = settings.TrackLanguages;
        ReportAlreadySaved(plan, plan.UntickAlreadySaved());
        return await ReviewAndRipAsync(settings, plan, makeMkv, drive, lookup, cancellationToken);
    }

    /// <summary>The checklist, then ripping, for a film or a TV disc alike.</summary>
    private async Task<int> ReviewAndRipAsync(AppSettings settings, RipPlan plan, MakeMkvClient makeMkv, OpticalDrive drive, DiscLookup lookup, CancellationToken cancellationToken)
    {
        while (true)
        {
            if (!Review(settings, plan))
                return 0;
            if (!ResolveFilmAlreadySaved(plan))
                continue;
            if (!ConfirmRip(plan))
                continue;
            if (CheckDestination(plan) is not { } go)
                return 0;
            if (go)
                break;
        }

        var ripped = await RipAsync(makeMkv, drive, plan, cancellationToken);

        // A disc TheDiscDB said it doesn't have, now named and saved: worth adding there.
        var saved = ripped.Outcomes.Any(o => o.Kind == RipOutcomeKind.Saved) || plan.Titles.Any(t => t.AlreadySaved);
        if (lookup.NotInTheDiscDb && saved && !ripped.Stopped)
            OfferContribution(settings);

        return ripped.ExitCode;
    }

    private static readonly DvdRelease NoListing = new("No dvdcompare listing", [], []);

    /// <summary>Not an edition: the user wants to search for a different film.</summary>
    private static readonly DvdRelease BackToSearch = new("Back to the film search", [], []);

    /// <summary>
    /// Shows the library folder in use, the media server it's for and the languages kept, with
    /// Enter to continue, F to switch folder (e.g. from Movies to TV Shows), S to change media
    /// server or L to choose languages, and U to update Discern when a newer release is out. Asks
    /// for the media server and a folder on the first run. Checks the folder's reachable each run,
    /// since a NAS share may not be connected.
    /// </summary>
    public string? ChooseLibrary(AppSettings settings)
    {
        updates.ShowNotice();
        while (true)
        {
            Ui.Step("Your library", Ui.Stage.Library);

            // Settings from before media servers could be chosen have none yet, so they're asked once too.
            if (settings.MediaServer is null)
                ChooseMediaServer(settings);

            var current = settings.LibraryFolder;
            if (current is null)
            {
                Ui.Info("Choose your library folder, e.g. your Movies folder, on this computer, an external drive or a NAS. " +
                        "Each film gets its own folder inside it. It's remembered for next time.");
                return SwitchLibrary(settings);
            }

            if (!Directory.Exists(current))
            {
                Ui.Warning($"Can't reach your library folder: {current}");
                Ui.Info("If it's on a NAS or an external drive, connect it, then choose Try again.");

                var next = Ui.Menu("What now?", [
                    new Ui.Choice<string>("Try again", "retry"),
                    new Ui.Choice<string>("Use a different library folder", "switch"),
                    new Ui.Choice<string>("Quit", "quit"),
                ]);
                if (next == "quit")
                    return null;
                if (next == "switch" && SwitchLibrary(settings) is { } switched)
                    return switched;
                continue;
            }

            EnsureLibraryKind(settings, current);
            Ui.SuccessMarkup($"Saving {Markup.Escape(KindText(settings.CurrentKind))} under {Theme.PathMarkup(current)}");
            Ui.Success(MediaServerText(settings));
            Ui.Success(PreferredLanguagesText(settings));
            AnsiConsole.WriteLine();
            Ui.Keys(_renaming
                ? $"Press {Ui.Key("Enter")} to continue, or {Ui.Key("Q")} to quit."
                : $"Press {Ui.Key("Enter")} to rip a disc, {Ui.Key("R")} to name files you've already ripped with the MakeMKV app, or {Ui.Key("Q")} to quit.");
            Ui.Keys($"To change these, press {Ui.Key("F")} for the library folder, {Ui.Key("S")} for the media server or {Ui.Key("L")} for the languages.");
            if (updates.CanInstall)
                Ui.Keys($"Press {Ui.Key("U")} to update to Discern {Markup.Escape(updates.Available!.Version)}.");

            var keys = new List<ConsoleKey> { ConsoleKey.F, ConsoleKey.S, ConsoleKey.L };
            if (!_renaming)
                keys.Add(ConsoleKey.R);
            if (updates.CanInstall)
                keys.Add(ConsoleKey.U);
            switch (Ui.WaitForEnterOrAny([.. keys]))
            {
                case null:
                    return current;
                case ConsoleKey.R:
                    _renaming = true;
                    return current;
                case ConsoleKey.S:
                    ChooseMediaServer(settings);
                    break;
                case ConsoleKey.L:
                    ChoosePreferredLanguages(settings);
                    break;
                case ConsoleKey.U:
                    if (updates.InstallAsync(updates.Available!).GetAwaiter().GetResult())
                    {
                        _updated = true;
                        return null;
                    }
                    break;
                default:
                    if (SwitchLibrary(settings) is { } chosen)
                        return chosen;
                    break;
            }
        }
    }

    /// <summary>
    /// Offers the library folders used before, plus a folder window for a new one. Saves and
    /// returns the choice, or returns null if the user keeps the current one or cancels.
    /// </summary>
    public string? SwitchLibrary(AppSettings settings)
    {
        var current = settings.LibraryFolder;

        // The folder window opens one level up, so sibling libraries (Movies, TV Shows) are right there.
        var browseFrom = current is null ? null : Path.GetDirectoryName(current.TrimEnd('/', '\\')) ?? current;

        string? picked;
        var others = settings.OtherLibraries;
        if (current is null)
        {
            picked = Ui.ChooseFolder("Choose your library folder", browseFrom);
        }
        else
        {
            const string browse = "\0browse", kind = "\0kind";
            var otherKind = settings.CurrentKind == LibraryKind.TvShows ? LibraryKind.Films : LibraryKind.TvShows;
            var choices = others
                .Select(folder => new Ui.Choice<string>(Directory.Exists(folder) ? folder : $"{folder}  (not connected)", folder))
                .Append(new Ui.Choice<string>("Browse for another folder…", browse))
                .Append(new Ui.Choice<string>($"{FolderNameOf(current)} holds {KindText(settings.CurrentKind)}: change it to {KindText(otherKind)}", kind))
                .Append(new Ui.Choice<string>($"Keep using {current}", null));

            var choice = Ui.Menu("Which library folder?", choices);
            if (choice == kind)
            {
                settings.SetKind(current, otherKind);
                settingsStore.Save(settings);
                Ui.Success($"{FolderNameOf(current)} holds {KindText(otherKind)} (remembered for next time)");
                return null;
            }

            picked = choice == browse ? Ui.ChooseFolder("Choose your library folder", browseFrom) : choice;
        }

        if (picked is null)
        {
            Ui.Info(current is null ? "No folder chosen." : "Library folder unchanged.");
            return null;
        }

        if (!Directory.Exists(picked))
        {
            Ui.Warning($"Can't reach {picked}. If it's on a NAS or an external drive, connect it first.");
            return null;
        }

        settings.UseLibrary(picked);
        settingsStore.Save(settings);
        Ui.Success($"Saving under {picked} (remembered for next time)");
        EnsureLibraryKind(settings, picked);
        return picked;
    }
}
