using Extras.Core.DvdCompare;

namespace Extras.Core.Tests.DvdCompare;

public class DvdCompareParserTests
{
    [Fact]
    public void Search_results_are_read_with_film_format_and_comparison()
    {
        var results = DvdCompareParser.ParseSearchResults(SamplePages.SearchResults);

        Assert.Equal(2, results.Count);

        var first = results[0];
        Assert.Equal("Example (The) (Blu-ray 4K) (2022)", first.RawTitle);
        Assert.Equal("film.php?fid=111", first.Href);
        Assert.Equal("Draw", first.Winner);
        Assert.Equal("Blu-ray ALL(America) vs Blu-ray ALL(Canada)", first.Comparison);
        Assert.Equal(new FilmTitle("The Example", 2022, "Blu-ray 4K"), first.Film);

        Assert.Equal("DVD", results[1].Film.Format);
    }

    [Fact]
    public void No_search_results_gives_an_empty_list()
    {
        Assert.Empty(DvdCompareParser.ParseSearchResults(SamplePages.NoSearchResults));
    }

    [Fact]
    public void Editions_with_timed_extras_are_read_and_others_skipped()
    {
        var releases = DvdCompareParser.ParseReleases(SamplePages.FilmPage);

        Assert.Equal(
            ["DVD R1 America - Studio X [2001 Release] · Special Edition", "DVD R2 United Kingdom - Studio Y"],
            releases.Select(r => r.Name));
    }

    [Fact]
    public void Extras_keep_their_order_disc_and_section()
    {
        var extras = DvdCompareParser.ParseReleases(SamplePages.FilmPage)[0].Extras;

        Assert.Equal(
            [
                "Deleted Scenes",
                "Scene at the Harbour",
                "Bjrn's Farewell",
                "Making the Example",
                "Another Film",
                "Interview with the Director",
                "Teaser - Part 1",
            ],
            extras.Select(e => e.Title));

        Assert.All(extras.Take(5), e => Assert.Equal("DISC ONE (DVD)", e.Disc));
        Assert.All(extras.Skip(5), e => Assert.Equal("DISC TWO (DVD)", e.Disc));
        Assert.Equal("Extras (with Play All)", extras[0].Section);
        Assert.Null(extras[5].Section);
    }

    [Fact]
    public void Nested_items_know_their_depth_and_parent()
    {
        var extras = DvdCompareParser.ParseReleases(SamplePages.FilmPage)[0].Extras;
        var deletedScenes = extras[0];
        var harbour = extras[1];
        var makingOf = extras[3];

        Assert.Equal(1, deletedScenes.Depth);
        Assert.Null(deletedScenes.ParentTitle);
        Assert.Equal(2, harbour.Depth);
        Assert.Equal("Deleted Scenes", harbour.ParentTitle);
        Assert.Equal(1, makingOf.Depth);
        Assert.Null(makingOf.ParentTitle);
    }

    [Fact]
    public void Durations_are_parsed_including_hours()
    {
        var extras = DvdCompareParser.ParseReleases(SamplePages.FilmPage)[0].Extras;

        Assert.Equal(TimeSpan.FromMinutes(6), extras[0].Duration);
        Assert.Equal(new TimeSpan(0, 12, 34), extras[3].Duration);
        Assert.Equal(new TimeSpan(1, 2, 3), extras[5].Duration);
    }

    [Fact]
    public void Duplicate_lines_and_untimed_items_are_dropped()
    {
        var extras = DvdCompareParser.ParseReleases(SamplePages.FilmPage)[0].Extras;

        Assert.Single(extras, e => e.Title == "Making the Example");
        Assert.DoesNotContain(extras, e => e.Title.Contains("Gallery"));
    }

    [Fact]
    public void Unreadable_characters_and_startup_trailers_are_flagged()
    {
        var extras = DvdCompareParser.ParseReleases(SamplePages.FilmPage)[0].Extras;

        Assert.Equal(["Bjrn's Farewell"], extras.Where(e => e.HasUnreadableCharacters).Select(e => e.Title));
        Assert.Equal(["Another Film"], extras.Where(e => e.IsStartupTrailer).Select(e => e.Title));
    }

    [Fact]
    public void The_film_line_is_read_as_the_film_not_an_extra()
    {
        var release = DvdCompareParser.ParseReleases(SamplePages.FilmPage)[0];

        var film = Assert.Single(release.FilmVersions);
        Assert.Equal(new FilmVersion("The Film", null, "DISC ONE (DVD)"), film);
        Assert.True(film.IsGeneric);
        Assert.Empty(release.CutsOnOneDisc);
        Assert.DoesNotContain(release.Extras, e => e.Title == "The Film");
    }

    [Fact]
    public void Named_cuts_are_read_with_running_times_once_each()
    {
        var release = DvdCompareParser.ParseReleases(SamplePages.MultiCutPage)[0];

        Assert.Equal(3, release.FilmVersions.Count);
        Assert.Equal(
            [("Theatrical Cut", new TimeSpan(1, 52, 35)), ("Extended Cut", new TimeSpan(2, 8, 10))],
            release.CutsOnOneDisc.Select(c => (c.Label, c.Duration!.Value)));
        Assert.Equal(["Theatrical Trailer"], release.Extras.Select(e => e.Title));
    }

    [Fact]
    public void A_combo_packs_4k_and_blu_ray_copies_are_not_two_cuts()
    {
        var release = DvdCompareParser.ParseReleases(SamplePages.MultiCutPage)[2];

        Assert.Equal(
            [("The Film", "DISC ONE (Blu-ray 4K)"), ("The Film", "DISC TWO (Blu-ray)")],
            release.FilmVersions.Select(v => (v.Label, v.Disc!)));
        Assert.All(release.FilmVersions, v => Assert.True(v.IsGeneric));
        Assert.Empty(release.CutsOnOneDisc);
    }

    [Fact]
    public void An_edition_listing_only_the_films_running_time_is_kept()
    {
        var release = DvdCompareParser.ParseReleases(SamplePages.MultiCutPage)[1];

        Assert.Empty(release.Extras);
        Assert.Equal(new TimeSpan(1, 48, 5), Assert.Single(release.FilmVersions).Duration);
    }

    [Fact]
    public void Unfamiliar_layout_falls_back_to_one_list_of_everything()
    {
        var releases = DvdCompareParser.ParseReleases(SamplePages.UnfamiliarLayout);

        var release = Assert.Single(releases);
        Assert.Equal("All editions on this page", release.Name);
        Assert.Equal(["Bonus One", "Bonus Two"], release.Extras.Select(e => e.Title));
    }

    [Fact]
    public void Page_without_extras_gives_no_releases()
    {
        Assert.Empty(DvdCompareParser.ParseReleases("<html><body>Not found</body></html>"));
    }
}
