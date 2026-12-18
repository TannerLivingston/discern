using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Spectre.Console;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>The film the disc is for. <see cref="Href"/> is null when there's no dvdcompare listing to use.</summary>
    private sealed record ChosenFilm(FilmTitle Film, string? Href);

    /// <summary>
    /// Searches dvdcompare, suggesting the disc's own label. If the film isn't there (or
    /// dvdcompare is down), the user can name it and carry on without listed extras.
    /// </summary>
    private async Task<ChosenFilm?> FindFilmAsync(string? suggestion, CancellationToken cancellationToken)
    {
        while (true)
        {
            Ui.Step("Find the film on dvdcompare.net", Ui.Stage.Names);
            if (suggestion is not null)
                Ui.Info("Press Enter to search for the disc's name, or type the film's title.");

            var prompt = new TextPrompt<string>("Film title:");
            if (suggestion is not null)
                prompt.DefaultValue(suggestion);
            var title = AnsiConsole.Prompt(prompt);

            IReadOnlyList<DvdCompareSearchResult> results;
            try
            {
                results = await Ui.Status().StartAsync(
                    "Searching dvdcompare.net…", _ => dvdCompare.SearchAsync(title, cancellationToken));
            }
            catch (DvdCompareException e)
            {
                Ui.Error(e.Message);
                var next = Ui.Menu("What now?", [
                    new Ui.Choice<string>("Try again", "retry"),
                    new Ui.Choice<string>("Carry on without dvdcompare (name the titles yourself)", "manual"),
                    new Ui.Choice<string>("Quit", null),
                ]);
                if (next == "manual")
                    return AskForFilmName(title);
                if (next is null)
                    return null;
                continue;
            }

            if (results.Count == 0)
            {
                Ui.Warning($"No matches for \"{title}\". Try fewer words or another spelling.");
                switch (Ui.Menu("What now?", [
                            new Ui.Choice<string>("Search again", "retry"),
                            new Ui.Choice<string>("Carry on without dvdcompare (name the titles yourself)", "manual"),
                            new Ui.Choice<string>("Quit", null),
                        ]))
                {
                    case "manual":
                        return AskForFilmName(title);
                    case null:
                        return null;
                }
                continue;
            }

            // "Search again" sits at the top, and Esc picks it, so it's never pages away; the
            // highlight still starts on the first match.
            const string manual = "\0manual";
            var searchAgain = new Ui.Choice<string>("↺ Search again (or press Esc)", null);
            var matches = results.Select(r => new Ui.Choice<string>(Describe(r), r.Href)).ToList();
            var choices = matches
                .Prepend(searchAgain)
                .Append(new Ui.Choice<string>("None of these: carry on without dvdcompare", manual));

            var picked = Ui.Menu($"{results.Count} {(results.Count == 1 ? "match" : "matches")}. Which film is on your disc? Esc searches again.", choices, onEscape: searchAgain, selected: matches[0]);
            if (picked == manual)
                return AskForFilmName(title);
            if (results.FirstOrDefault(r => r.Href == picked) is { } result)
            {
                Ui.Success(Describe(result));
                return new ChosenFilm(result.Film, result.Href);
            }
        }

        static string Describe(DvdCompareSearchResult result) =>
            $"{result.Film.DisplayName} · {result.Film.DiscFormat}";
    }

    /// <summary>The film's name and year, typed, for the folder name.</summary>
    private static ChosenFilm AskForFilmName(string typed)
    {
        Ui.Info("The film's folder is named \"Title (Year)\", which is how media servers find it.");
        var text = AnsiConsole.Prompt(new TextPrompt<string>("Film title and year, e.g. Apollo 13 (1995):").DefaultValue(typed));
        var film = FilmTitle.Parse(text);
        Ui.Success(film.DisplayName);
        return new ChosenFilm(film, null);
    }

    /// <summary>
    /// Lists the film's editions, the ones whose extras best match this disc first, so the
    /// right edition is usually at the top. Returns <see cref="BackToSearch"/> if the user wants
    /// a different film, and null if they quit.
    /// </summary>
    private async Task<DvdRelease?> PickReleaseAsync(ChosenFilm film, DiscInfo disc, TimeSpan tolerance, CancellationToken cancellationToken)
    {
        Ui.Step("Pick your edition", Ui.Stage.Names);

        IReadOnlyList<DvdRelease> releases;
        try
        {
            releases = await Ui.Status().StartAsync(
                "Loading the comparison page…", _ => dvdCompare.GetReleasesAsync(film.Href!, cancellationToken));
        }
        catch (DvdCompareException e)
        {
            Ui.Error(e.Message);
            return Ui.Menu("What now?", [
                new Ui.Choice<DvdRelease>("Carry on without dvdcompare (name the titles yourself)", NoListing),
                new Ui.Choice<DvdRelease>("← Pick a different film", BackToSearch),
                new Ui.Choice<DvdRelease>("Quit", null),
            ]);
        }

        if (releases.Count == 0)
        {
            Ui.Warning("dvdcompare doesn't list any timed extras for this film, so you'll name the titles yourself.");
            return NoListing;
        }

        var scored = releases
            .Select((release, order) => (Release: release, Match: TitleMatcher.Match(disc, release, tolerance), Order: order))
            .OrderByDescending(r => r.Match.ExtrasFound)
            .ThenBy(r => r.Order)
            .ToList();

        if (scored.Count == 1)
        {
            Ui.Success($"{scored[0].Release.Name}  ({Found(scored[0].Match)})");
            return scored[0].Release;
        }

        if (scored[0].Match.ExtrasFound > 0)
            Ui.Info("Editions whose extras are on your disc are listed first. Pick the one matching your disc's case.");
        else
            Ui.Info("None of these editions' extras match your disc's titles by length. Pick the one matching your disc's case; you can name the titles yourself.");

        var back = new Ui.Choice<DvdRelease>("← Pick a different film (or press Esc)", BackToSearch);
        var editions = scored.Select(r => new Ui.Choice<DvdRelease>($"{r.Release.Name}  ({Found(r.Match)})", r.Release)).ToList();
        var release = Ui.Menu($"{releases.Count} editions:", editions.Prepend(back), onEscape: back, selected: editions[0])!;
        if (!ReferenceEquals(release, BackToSearch))
            Ui.Success(release.Name);
        return release;

        static string Found(MatchResult match) =>
            match.Listed.Count == 0 ? "no timed extras" : $"{match.ExtrasFound} of {match.Listed.Count} extras found on this disc";
    }
}
