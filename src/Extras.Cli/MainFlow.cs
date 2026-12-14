using System.Text.RegularExpressions;
using Extras.Core.Diagnostics;
using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Settings;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// The guided flow: library folder, disc, film on dvdcompare, edition, the checklist of titles,
/// then ripping. The disc is read in the background while you find the film.
/// </summary>
internal sealed partial class MainFlow(SettingsStore settingsStore, DvdCompareClient dvdCompare, RunLog runLog)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = settingsStore.Load();

        var library = ChooseLibrary(settings);
        if (library is null)
            return 1;

        var makeMkvPath = MakeMkvLocator.Find(settings.MakeMkvPath);
        if (makeMkvPath is null)
        {
            Ui.Error("Can't find MakeMKV. Install it from makemkv.com, then run this again.");
            Ui.Info($"If it's installed somewhere unusual, set \"MakeMkvPath\" in {settingsStore.FilePath}.");
            return 1;
        }

        var makeMkv = new MakeMkvClient(new MakeMkvProcessRunner(makeMkvPath));
        var drive = await FindDiscAsync(makeMkv, cancellationToken);
        if (drive is null)
            return 0;

        using var scan = new BackgroundScan(makeMkv, drive, cancellationToken);
        Ui.Info("Reading the disc in the background while you find the film.");

        var film = await FindFilmAsync(DiscLabel.ToSearchText(drive.DiscName), cancellationToken);
        if (film is null)
            return 0;

        var disc = await WaitForScanAsync(scan, drive);
        if (disc is null)
            return 1;

        var release = film.Href is null ? NoListing : await PickReleaseAsync(film, disc, cancellationToken);
        if (release is null)
            return 0;

        var plan = RipPlan.Create(TitleMatcher.Match(disc, release), Path.Combine(library, FileNamer.MovieFolderName(film.Film)));
        var alreadySaved = plan.UntickAlreadySaved();
        if (alreadySaved.Count > 0)
            Ui.Info($"{alreadySaved.Count} extra(s) are already in the film's folder, so they're unticked.");

        while (true)
        {
            if (!Review(settings, plan))
                return 0;
            if (!ResolveFilmAlreadySaved(plan))
                continue;
            if (ConfirmRip(plan))
                break;
        }

        return await RipAsync(makeMkv, drive, plan, cancellationToken);
    }

    private static readonly DvdRelease NoListing = new("No dvdcompare listing", [], []);

    /// <summary>
    /// Shows the library folder in use, with Enter to continue or L to switch (e.g. from Movies to
    /// TV Shows). Asks for one on the first run. Checks it's reachable each run, since a NAS share
    /// may not be connected.
    /// </summary>
    public string? ChooseLibrary(AppSettings settings)
    {
        Ui.Step("Library folder");

        while (true)
        {
            var current = settings.LibraryFolder;
            if (current is null)
            {
                Ui.Info("Choose your library folder, e.g. the Movies folder on your NAS. " +
                        "Each film gets its own folder inside it. It's remembered for next time.");
                return SwitchLibrary(settings);
            }

            if (!Directory.Exists(current))
            {
                Ui.Warning($"Can't reach your library folder: {current}");
                Ui.Info("If it's on your NAS, connect the share (in Finder or File Explorer), then choose Try again.");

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

            AnsiConsole.MarkupLine($"[green]✓[/] Saving under [bold]{Markup.Escape(current)}[/]");
            AnsiConsole.MarkupLine("  Press [bold]Enter[/] to continue, or [bold]L[/] to use a different library folder.");
            if (!Ui.WaitForEnterOr(ConsoleKey.L))
                return current;

            if (SwitchLibrary(settings) is { } chosen)
                return chosen;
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
        if (others.Count == 0)
        {
            picked = Ui.ChooseFolder("Choose your library folder", browseFrom);
        }
        else
        {
            const string browse = "\0browse";
            var choices = others
                .Select(folder => new Ui.Choice<string>(Directory.Exists(folder) ? folder : $"{folder}  (not connected)", folder))
                .Append(new Ui.Choice<string>("Browse for another folder…", browse));
            if (current is not null)
                choices = choices.Append(new Ui.Choice<string>($"Keep using {current}", null));

            var choice = Ui.Menu("Which library folder?", choices);
            picked = choice == browse ? Ui.ChooseFolder("Choose your library folder", browseFrom) : choice;
        }

        if (picked is null)
        {
            Ui.Info(current is null ? "No folder chosen." : "Library folder unchanged.");
            return null;
        }

        if (!Directory.Exists(picked))
        {
            Ui.Warning($"Can't reach {picked}. If it's on your NAS, connect the share first.");
            return null;
        }

        settings.UseLibrary(picked);
        settingsStore.Save(settings);
        Ui.Success($"Saving under {picked} (remembered for next time)");
        WarnIfTvLibrary(picked);
        return picked;
    }

    /// <summary>Discs are laid out as films for now; TV seasons need their own layout.</summary>
    private static void WarnIfTvLibrary(string folder)
    {
        var name = Path.GetFileName(folder.TrimEnd('/', '\\'));
        if (Regex.IsMatch(name, @"\b(?:tv|television|shows?|series)\b", RegexOptions.IgnoreCase))
            Ui.Warning("This looks like a TV library. For now the app lays discs out as films; season folders and episode names (S01E01) come later.");
    }
}
