using Extras.Core;
using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Paths;
using Extras.Core.Planning;
using Extras.Core.Settings;
using Extras.Core.TvMaze;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// TV discs: the show and its episodes, from TheDiscDB when it knows the disc, otherwise from
/// TVmaze (the show, then the season, then the disc's episodes numbered in disc order). The
/// checklist, confirmation and ripping are the same as a film's.
/// </summary>
internal sealed partial class MainFlow
{
    private TvMazeClient? _tvMaze;

    private TvMazeClient TvMaze => _tvMaze ??= new TvMazeClient(AppPaths.CacheDirectory);

    /// <summary>The show the disc is from. <see cref="OnTvMaze"/> is null when it was typed, with no episode guide.</summary>
    private sealed record ChosenShow(FilmTitle Show, TvMazeShow? OnTvMaze);

    /// <summary>The season picked, and its episodes to name titles by (empty without TVmaze).</summary>
    private sealed record ChosenSeason(int Season, IReadOnlyList<GuideEpisode> Guide);

    /// <summary>Not a season: the user wants to search for a different show.</summary>
    private static readonly ChosenSeason BackToShowSearch = new(-1, []);

    /// <summary>
    /// A disc TheDiscDB knows is a TV disc when TheDiscDB says it's a series. Any other disc is a
    /// TV disc when the library folder holds TV shows.
    /// </summary>
    private static bool IsTvDisc(AppSettings settings, string library, DiscLookup lookup) =>
        lookup.Known is { } known
            ? known.IsSeries
            : lookup.IsSeries || (settings.KindOf(library) ?? AppSettings.GuessKind(library)) == LibraryKind.TvShows;

    private static string KindText(LibraryKind kind) => kind == LibraryKind.TvShows ? "TV shows" : "films";

    private static string FolderNameOf(string folder) => Path.GetFileName(folder.TrimEnd('/', '\\')) is { Length: > 0 } name ? name : folder;

    /// <summary>Asks what <paramref name="folder"/> holds the first time it's used, suggesting a guess from its name.</summary>
    private void EnsureLibraryKind(AppSettings settings, string folder)
    {
        if (settings.KindOf(folder) is null)
            AskLibraryKind(settings, folder);
    }

    /// <summary>Asks whether <paramref name="folder"/> holds films or TV shows, and remembers it.</summary>
    private void AskLibraryKind(AppSettings settings, string folder)
    {
        var name = FolderNameOf(folder);
        var guess = settings.KindOf(folder) ?? AppSettings.GuessKind(folder);
        var choices = new List<Ui.Choice<LibraryKind>>
        {
            new("Films: each film gets its own folder, e.g. \"Apollo 13 (1995)\"", LibraryKind.Films),
            new("TV shows: each show gets its own folder, with a folder for each season", LibraryKind.TvShows),
        };
        var picked = Ui.Menu($"What's in {name}?", choices, selected: choices.First(c => c.Value == guess));

        settings.SetKind(folder, picked);
        settingsStore.Save(settings);
        Ui.Success($"{name} holds {KindText(picked)} (remembered for next time)");
    }

    /// <summary>
    /// The disc is a TV series (TheDiscDB says so), but the library folder holds films: offers to
    /// save it in another library folder instead. Returns the library folder to use.
    /// </summary>
    private string ConfirmTvLibrary(AppSettings settings, string library)
    {
        if (settings.KindOf(library) != LibraryKind.Films)
            return library;

        var name = FolderNameOf(library);
        Ui.Warning($"This disc is a TV series, but {name} holds films.");
        var choice = Ui.Menu("Where should the show go?", [
            new Ui.Choice<string>("Use a different library folder…", "switch"),
            new Ui.Choice<string>($"Save it in {name} anyway", null),
        ]);
        return choice == "switch" && SwitchLibrary(settings) is { } switched ? switched : library;
    }

    /// <summary>TheDiscDB says the disc is a film, but the library folder holds TV shows.</summary>
    private static void WarnIfFilmInTvLibrary(AppSettings settings, string library, DiscLookup lookup)
    {
        if (lookup.Known is { IsSeries: false } && settings.KindOf(library) == LibraryKind.TvShows)
            Ui.Warning($"TheDiscDB lists this disc as a film, but {FolderNameOf(library)} holds TV shows. "
                       + "It's saved as a film; to save it in another library folder, choose \"Change where it's saved…\" in the list of titles.");
    }

    /// <summary>
    /// A TV disc, from the lookup to the end: names its episodes, then shows the checklist and
    /// rips like a film.
    /// </summary>
    private async Task<int> RunTvAsync(
        AppSettings settings, string library, MakeMkvClient makeMkv, OpticalDrive drive, BackgroundScan scan, DiscLookup lookup, CancellationToken cancellationToken)
    {
        DiscInfo? disc = null;
        MatchResult? match = null;
        TvShow? show = null;
        var minimumLength = TimeSpan.FromSeconds(makeMkv.MinLengthSeconds);
        library = ConfirmTvLibrary(settings, library);

        if (lookup.Known is { IsSeries: true } known)
        {
            disc = await WaitForScanAsync(scan, drive);
            if (disc is null)
                return 1;

            match = EpisodeMatcher.Match(disc, known, minimumLength, settings.MatchTolerance);
            if (match is null)
                Ui.Warning("TheDiscDB's entry doesn't line up with what MakeMKV found on this disc, so you'll find the show on TVmaze instead.");
            else
                show = new TvShow(known.Film, []);
        }

        if (match is null)
        {
            if (!scan.Task.IsCompleted)
                Ui.Info("Reading the disc in the background while you find the show.");

            var (suggestion, labelSeason) = TvDiscLabel.Read(drive.DiscName);
            while (true)
            {
                if (await FindShowAsync(suggestion, cancellationToken) is not { } chosen)
                    return 0;

                var season = await PickSeasonAsync(chosen, labelSeason, cancellationToken);
                if (season is null)
                    return 0;
                if (ReferenceEquals(season, BackToShowSearch))
                    continue;

                disc ??= await WaitForScanAsync(scan, drive);
                if (disc is null)
                    return 1;

                show = new TvShow(chosen.Show, season.Guide, chosen.OnTvMaze is null ? null : "TVmaze");
                var layout = new EpisodeLayout(Path.Combine(library, show.FolderName), settings.MediaServerProfile);
                var first = new EpisodeNumber(season.Season, layout.FirstUnsaved(season.Season));
                match = EpisodeMatcher.Assign(disc, first, season.Guide, $"{chosen.Show.Name}, season {season.Season}");
                if (EpisodeMatcher.CheckRuntimes(match, season.Guide, season.Season) is { } warning)
                    Ui.Warning(warning);
                break;
            }
        }

        var plan = RipPlan.CreateForShow(match, show!, Path.Combine(library, show!.FolderName), settings.MediaServerProfile);
        plan.Languages = settings.TrackLanguages;
        ReportEpisodesAlreadySaved(plan, plan.UntickAlreadySaved());
        return await ReviewAndRipAsync(settings, plan, makeMkv, drive, lookup, cancellationToken);
    }

    /// <summary>
    /// Searches TVmaze for the show, suggesting the disc's own label. If the show isn't there (or
    /// TVmaze can't be reached), the user can type its name and carry on without episode names.
    /// </summary>
    private async Task<ChosenShow?> FindShowAsync(string? suggestion, CancellationToken cancellationToken)
    {
        while (true)
        {
            Ui.Step("Find the show on TVmaze", Ui.Stage.Names);
            if (suggestion is not null)
                Ui.Info("Press Enter to search for the disc's name, or type the show's name.");

            var prompt = new TextPrompt<string>("Show name:");
            if (suggestion is not null)
                prompt.DefaultValue(suggestion);
            var name = AnsiConsole.Prompt(prompt);

            IReadOnlyList<TvMazeShow> results;
            try
            {
                results = await AnsiConsole.Status().StartAsync("Searching TVmaze…", _ => TvMaze.SearchAsync(name, cancellationToken));
            }
            catch (TvMazeException e)
            {
                Ui.Error(e.Message);
                var next = Ui.Menu("What now?", [
                    new Ui.Choice<string>("Try again", "retry"),
                    new Ui.Choice<string>("Carry on without TVmaze (episodes are numbered, not named)", "manual"),
                    new Ui.Choice<string>("Quit", null),
                ]);
                if (next == "manual")
                    return AskForShowName(name);
                if (next is null)
                    return null;
                continue;
            }

            if (results.Count == 0)
            {
                Ui.Warning($"No shows called \"{name}\" on TVmaze. Try fewer words or another spelling.");
                switch (Ui.Menu("What now?", [
                            new Ui.Choice<string>("Search again", "retry"),
                            new Ui.Choice<string>("Carry on without TVmaze (episodes are numbered, not named)", "manual"),
                            new Ui.Choice<string>("Quit", null),
                        ]))
                {
                    case "manual":
                        return AskForShowName(name);
                    case null:
                        return null;
                }
                continue;
            }

            const string manual = "\0manual";
            var searchAgain = new Ui.Choice<string>("↺ Search again (or press Esc)", null);
            var matches = results.Select(r => new Ui.Choice<string>(Describe(r), r.Id.ToString())).ToList();
            var choices = matches
                .Prepend(searchAgain)
                .Append(new Ui.Choice<string>("None of these: carry on without TVmaze", manual));

            var picked = Ui.Menu($"{results.Count} {(results.Count == 1 ? "show" : "shows")}. Which show is your disc from? Esc searches again.", choices, onEscape: searchAgain, selected: matches[0]);
            if (picked == manual)
                return AskForShowName(name);
            if (results.FirstOrDefault(r => r.Id.ToString() == picked) is { } result)
            {
                Ui.Success(Describe(result));
                Ui.Info(TvMazeClient.Credit);
                return new ChosenShow(new FilmTitle(result.Name, result.Year, null), result);
            }
        }

        static string Describe(TvMazeShow show)
        {
            var name = show.Year is { } year ? $"{show.Name} ({year})" : show.Name;
            return show.Network is { } network ? $"{name} · {network}" : name;
        }
    }

    /// <summary>The show's name and year, typed, for the folder name.</summary>
    private static ChosenShow AskForShowName(string typed)
    {
        Ui.Info("The show's folder is named \"Show (Year)\", with the year it first aired, which is how media servers find it.");
        var text = AnsiConsole.Prompt(new TextPrompt<string>("Show name and year, e.g. Example Show (2005):").DefaultValue(typed));
        var show = FilmTitle.Parse(text);
        Ui.Success(show.DisplayName);
        return new ChosenShow(new FilmTitle(show.Name, show.Year, null), null);
    }

    /// <summary>
    /// Lists the show's seasons on TVmaze (the disc label's season first, when it names one) and
    /// fetches the season's episodes. Without TVmaze, asks for the season's number. Returns
    /// <see cref="BackToShowSearch"/> to pick a different show, or null to quit.
    /// </summary>
    private async Task<ChosenSeason?> PickSeasonAsync(ChosenShow show, int? labelSeason, CancellationToken cancellationToken)
    {
        Ui.Step("Pick the season", Ui.Stage.Names);
        if (show.OnTvMaze is not { } onTvMaze)
            return new ChosenSeason(AskForSeason(labelSeason), []);

        IReadOnlyList<TvMazeSeason> seasons;
        try
        {
            seasons = await AnsiConsole.Status().StartAsync("Loading the show's seasons…", _ => TvMaze.SeasonsAsync(onTvMaze.Id, cancellationToken));
        }
        catch (TvMazeException e)
        {
            Ui.Error(e.Message);
            return Ui.Menu("What now?", [
                    new Ui.Choice<string>("Carry on without TVmaze (type the season; episodes are numbered, not named)", "manual"),
                    new Ui.Choice<string>("← Pick a different show", "back"),
                    new Ui.Choice<string>("Quit", null),
                ]) switch
                {
                    "manual" => new ChosenSeason(AskForSeason(labelSeason), []),
                    "back" => BackToShowSearch,
                    _ => null,
                };
        }

        if (seasons.Count == 0)
        {
            Ui.Warning("TVmaze doesn't list any seasons for this show, so episodes are numbered, not named.");
            return new ChosenSeason(AskForSeason(labelSeason), []);
        }

        var back = new Ui.Choice<TvMazeSeason>("← Pick a different show (or press Esc)", null);
        var choices = seasons.Select(s => new Ui.Choice<TvMazeSeason>(Describe(s), s)).ToList();
        var suggested = choices.FirstOrDefault(c => c.Value!.Number == labelSeason) ?? choices[0];
        if (labelSeason is not null && suggested.Value!.Number == labelSeason)
            Ui.Info($"The disc's label says season {labelSeason}.");
        var season = Ui.Menu($"{seasons.Count} {(seasons.Count == 1 ? "season" : "seasons")}:", choices.Prepend(back), onEscape: back, selected: suggested);
        if (season is null)
            return BackToShowSearch;

        IReadOnlyList<GuideEpisode> guide;
        try
        {
            var episodes = await AnsiConsole.Status().StartAsync("Loading the season's episodes…", _ => TvMaze.EpisodesAsync(season.Id, cancellationToken));
            guide = TvMazeClient.ToGuide(episodes);
        }
        catch (TvMazeException e)
        {
            Ui.Warning($"{e.Message} Episodes are numbered, but not named.");
            guide = [];
        }

        Ui.Success($"Season {season.Number}" + (guide.Count > 0 ? $" ({guide.Count} episodes)" : ""));
        return new ChosenSeason(season.Number, guide);

        static string Describe(TvMazeSeason season)
        {
            var details = new List<string>();
            if (season.Year is { } year)
                details.Add(year.ToString());
            if (season.EpisodeCount is { } count)
                details.Add($"{count} episode{(count == 1 ? "" : "s")}");
            return details.Count > 0 ? $"Season {season.Number} ({string.Join(", ", details)})" : $"Season {season.Number}";
        }
    }

    private static int AskForSeason(int? suggestion)
    {
        var prompt = new TextPrompt<int>("Which season is this disc? (0 for specials)")
            .Validate(n => n is >= 0 and <= 999 ? ValidationResult.Success() : ValidationResult.Error("[red]Type a season number, e.g. 1.[/]"));
        prompt.DefaultValue(suggestion ?? 1);
        return AnsiConsole.Prompt(prompt);
    }

    /// <summary>Says which episodes are already in the show's season folders and were unticked for that reason.</summary>
    private static void ReportEpisodesAlreadySaved(RipPlan plan, IReadOnlyList<PlannedTitle> unticked)
    {
        if (unticked.Count == 0)
            return;

        var folder = Path.GetFileName(plan.MovieFolder);
        var episodes = unticked.Where(t => t.Role == PlannedRole.Episode).ToList();
        if (episodes.Count > 0)
        {
            var codes = string.Join(", ", episodes.Take(6).Select(t => t.Episode!.Code)) + (episodes.Count > 6 ? ", …" : "");
            AnsiConsole.MarkupLine($"[green]✓[/] {(episodes.Count == 1 ? "1 episode is" : $"{episodes.Count} episodes are")} already saved in {Markup.Escape(folder)}, so "
                                   + $"{(episodes.Count == 1 ? "it's" : "they're")} unticked: {Markup.Escape(codes)}.");
        }

        var extras = unticked.Where(t => t.Role != PlannedRole.Episode).ToList();
        if (extras.Count > 0)
        {
            var names = string.Join(", ", extras.Take(5).Select(t => t.Name)) + (extras.Count > 5 ? ", …" : "");
            AnsiConsole.MarkupLine($"[green]✓[/] {(extras.Count == 1 ? "1 extra is" : $"{extras.Count} extras are")} already saved there too, so "
                                   + $"{(extras.Count == 1 ? "it's" : "they're")} unticked: {Markup.Escape(names)}.");
        }
    }

    /// <summary>The checklist's opening lines for a TV disc: where the names came from, and how the episodes were numbered.</summary>
    private static void ShowTvSummary(RipPlan plan)
    {
        var match = plan.MatchResult;
        var episodes = plan.Episodes;
        var count = episodes.Sum(t => t.Episode!.Count);
        var what = count == 1 ? "1 episode" : $"{count} episodes";

        if (match.Source == NameSource.TheDiscDb)
        {
            var extras = match.Listed.Count == 0 ? ""
                : match.ExtrasFound == match.Listed.Count ? $" and all {match.Listed.Count} extras it names"
                : $" and {match.ExtrasFound} of the {match.Listed.Count} extras it names";
            Ui.Info($"Names from TheDiscDB: {match.Disc}. Found {what}{extras}.");
        }
        else if (episodes.Count > 0)
        {
            var first = episodes[0].Episode!;
            Ui.Info($"Found {what}, numbered in disc order from {first.Code}. If that's not right, choose \"Number the episodes from another episode…\".");
            var layout = plan.Layout();
            var saved = layout.SavedCount(first.Season);
            if (saved > 0 && first.Episode > 1 && first.Episode == layout.FirstUnsaved(first.Season))
                Ui.Info($"{saved} episode{(saved == 1 ? " is" : "s are")} of season {first.Season} already saved, so numbering starts after {(saved == 1 ? "it" : "them")}.");
        }
        else
        {
            Ui.Warning("No titles on this disc are the length of episodes. Mark the episodes yourself with \"Rename a title, change its episode number…\".");
        }

        if (plan.Show?.GuideSource is not null)
            Ui.Info(TvMazeClient.Credit);
        if (plan.Profile.TvExtrasNote is { } note && plan.Ticked.Any(t => t.Role == PlannedRole.Extra))
            Ui.Info(note);
    }

    /// <summary>Asks which episode the first of the disc's episodes is, and numbers the rest after it in disc order.</summary>
    private static void NumberEpisodesFrom(RipPlan plan)
    {
        var episodes = plan.Episodes;
        if (episodes.Count == 0)
        {
            Ui.Info("No titles are marked as episodes. Mark one with \"Rename a title, change its episode number…\".");
            return;
        }

        var current = episodes[0].Episode!;
        Ui.Info($"The disc's {episodes.Count} episode titles are numbered in disc order. Type the first one's number, e.g. S{current.Season:00}E05, or just 5 for season {current.Season}.");
        var first = AskEpisodeNumber("First episode:", current, current.Season);
        var saved = plan.NumberEpisodesFrom(first);
        Ui.Success($"Numbered from {plan.Episodes[0].Episode!.Code} to {plan.Episodes[^1].Episode!.Code}.");
        ReportEpisodesAlreadySaved(plan, saved);
    }

    /// <summary>The checklist's actions for one title of a TV disc: tick, rename, number, or mark as an extra.</summary>
    private static void EditTvTitle(RipPlan plan, PlannedTitle title)
    {
        var kinds = plan.Profile.Kinds;
        var actions = new List<Ui.Choice<string>> { new(title.Ticked ? "Don't rip it" : "Rip it", "toggle") };
        actions.Add(new(title.Role == PlannedRole.Episode ? "Rename it (the episode's title)…" : "Rename it…", "rename"));
        actions.Add(new(title.Role == PlannedRole.Episode ? "Change its episode number…" : "This is an episode…", "episode"));
        if (title.Role == PlannedRole.Extra && kinds.Count > 1)
            actions.Add(new("Move it to another folder…", "folder"));
        if (title.Role != PlannedRole.Extra)
            actions.Add(kinds.Count > 1 ? new("This is an extra…", "folder") : new("This is an extra", "folder"));
        actions.Add(new("← Back", null));

        switch (Ui.Menu($"Title {title.Title.Index} ({Durations.Format(title.Title.Duration)}):", actions))
        {
            case "toggle":
                title.Ticked = !title.Ticked;
                break;

            case "rename":
                var typed = AnsiConsole.Prompt(new TextPrompt<string>(title.Role == PlannedRole.Episode ? "Episode title (leave it blank for none):" : "New name:")
                    .AllowEmpty()
                    .DefaultValue(title.Name));
                var name = FileNamer.ToSafeName(typed);
                if (name.Length > 0 || title.Role == PlannedRole.Episode)
                {
                    title.Name = name;
                    title.Renamed = true;
                }
                break;

            case "episode":
                var season = title.Episode?.Season ?? plan.Episodes.FirstOrDefault()?.Episode!.Season ?? 1;
                Ui.Info($"Type the episode, e.g. S{season:00}E03, or S{season:00}E03-E04 for one title holding two. Season 0 is specials.");
                var number = AskEpisodeNumber("Episode:", title.Episode, season);
                plan.MakeEpisode(title, number);
                if (plan.Layout().IsSaved(number))
                    Ui.Warning($"{number.Code} is already saved in {Path.GetFileName(plan.MovieFolder)}. If you rip it, this copy is saved beside it.");
                break;

            case "folder":
                var kind = kinds.Count > 1
                    ? Ui.Menu("Which folder?", kinds.Select(k => new Ui.Choice<ExtraKind>(plan.Profile.ExtrasFolder(k), k)))
                    : title.Kind;
                plan.MakeExtra(title, kind);
                break;
        }
    }

    private static EpisodeNumber AskEpisodeNumber(string question, EpisodeNumber? current, int season)
    {
        var prompt = new TextPrompt<string>(question)
            .Validate(text => EpisodeNumber.TryParse(text, out _, season)
                ? ValidationResult.Success()
                : ValidationResult.Error($"[red]Type it like S{season:00}E03, or just the episode's number.[/]"));
        if (current is not null)
            prompt.DefaultValue(current.Code);
        EpisodeNumber.TryParse(AnsiConsole.Prompt(prompt), out var number, season);
        return number;
    }
}
