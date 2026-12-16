using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.TheDiscDb;

namespace Extras.Core.Tests.Matching;

/// <summary>Naming a TV disc's titles as episodes. The show, discs and lengths are made up.</summary>
public class EpisodeMatcherTests
{
    private static TitleMatch For(MatchResult result, int index) => result.Titles.Single(t => t.Title.Index == index);

    private static IReadOnlyList<GuideEpisode> Season2Guide(int episodes = 10) =>
        Enumerable.Range(1, episodes).Select(n => new GuideEpisode(2, n, $"Episode Name {n}", TimeSpan.FromMinutes(60))).ToList();

    // ---- In disc order (TVmaze) ----

    [Fact]
    public void Numbers_the_episode_length_titles_in_disc_order_and_names_them_from_the_guide()
    {
        var disc = Build.Disc(
            Build.Title(0, "0:44:10"),
            Build.Title(1, "0:43:02"),
            Build.Title(2, "0:45:30"),
            Build.Title(3, "0:12:40"),
            Build.Title(4, "0:00:20"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(2, 1), Season2Guide(), "Quillfeather Bay, season 2");

        Assert.Equal(NameSource.TvMaze, match.Source);
        Assert.Equal(new EpisodeNumber(2, 1), For(match, 0).Episode);
        Assert.Equal(new EpisodeNumber(2, 2), For(match, 1).Episode);
        Assert.Equal(new EpisodeNumber(2, 3), For(match, 2).Episode);
        Assert.Equal("Episode Name 2", For(match, 1).Extra!.Title);
        Assert.Equal(TitleRole.Unknown, For(match, 3).Role);
        Assert.Equal(TitleRole.Unknown, For(match, 4).Role);
    }

    [Fact]
    public void Starts_from_the_episode_given()
    {
        var disc = Build.Disc(Build.Title(0, "0:22:00"), Build.Title(1, "0:21:40"), Build.Title(2, "0:22:31"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(2, 5), Season2Guide());

        Assert.Equal([5, 6, 7], match.Titles.Select(t => t.Episode!.Episode));
        Assert.Equal("Episode Name 7", For(match, 2).Extra!.Title);
    }

    [Fact]
    public void Disc_order_is_the_titles_order_not_their_lengths()
    {
        var disc = Build.Disc(Build.Title(3, "0:22:50"), Build.Title(1, "0:21:10"), Build.Title(2, "0:22:00"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(1, 1), []);

        Assert.Equal(1, For(match, 1).Episode!.Episode);
        Assert.Equal(2, For(match, 2).Episode!.Episode);
        Assert.Equal(3, For(match, 3).Episode!.Episode);
        Assert.Equal("", For(match, 1).Extra!.Title);
    }

    [Fact]
    public void A_play_all_as_long_as_the_episodes_together_is_left_out()
    {
        var disc = Build.Disc(
            Build.Title(0, "1:28:04"),
            Build.Title(1, "0:22:00"),
            Build.Title(2, "0:21:59"),
            Build.Title(3, "0:22:03"),
            Build.Title(4, "0:22:02"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(1, 1), []);

        Assert.Equal(TitleRole.PlayAll, For(match, 0).Role);
        Assert.Contains("4 other titles", For(match, 0).Note);
        Assert.Equal([1, 2, 3, 4], match.Titles.Where(t => t.Role == TitleRole.Episode).Select(t => t.Episode!.Episode));
    }

    [Fact]
    public void A_play_all_made_of_the_episodes_segments_is_left_out()
    {
        var disc = Build.Disc(
            Build.Title(0, "0:44:00", segments: "1"),
            Build.Title(1, "0:44:00", segments: "2"),
            Build.Title(2, "1:29:30", segments: "1,2,3"),
            Build.Title(3, "0:44:30", segments: "3"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(1, 1), []);

        Assert.Equal(TitleRole.PlayAll, For(match, 2).Role);
        Assert.Equal([0, 1, 3], match.Titles.Where(t => t.Role == TitleRole.Episode).Select(t => t.Title.Index));
    }

    [Fact]
    public void Extras_of_other_lengths_are_left_for_the_checklist()
    {
        // Six short featurettes outnumber the four episodes, but the episodes are most of the disc.
        var disc = Build.Disc(
            Build.Title(0, "0:22:00"), Build.Title(1, "0:22:10"), Build.Title(2, "0:21:50"), Build.Title(3, "0:22:20"),
            Build.Title(4, "0:09:00"), Build.Title(5, "0:10:30"), Build.Title(6, "0:08:40"),
            Build.Title(7, "0:09:50"), Build.Title(8, "0:10:10"), Build.Title(9, "0:11:00"),
            Build.Title(10, "0:52:00"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(1, 1), []);

        Assert.Equal([0, 1, 2, 3], match.Titles.Where(t => t.Role == TitleRole.Episode).Select(t => t.Title.Index));
        Assert.All(match.Titles.Where(t => t.Title.Index >= 4), t => Assert.Equal(TitleRole.Unknown, t.Role));
        Assert.Contains("Longer than the episodes", For(match, 10).Note);
    }

    [Fact]
    public void Very_short_titles_are_never_episodes()
    {
        var disc = Build.Disc(Build.Title(0, "0:03:00"), Build.Title(1, "0:03:10"), Build.Title(2, "0:02:55"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(1, 1), []);

        Assert.DoesNotContain(match.Titles, t => t.Role == TitleRole.Episode);
    }

    [Fact]
    public void Titles_past_the_seasons_last_episode_are_left_unnumbered()
    {
        var disc = Build.Disc(Build.Title(0, "0:44:00"), Build.Title(1, "0:44:10"), Build.Title(2, "0:43:50"));

        var match = EpisodeMatcher.Assign(disc, new EpisodeNumber(2, 9), Season2Guide(10));

        Assert.Equal(9, For(match, 0).Episode!.Episode);
        Assert.Equal(10, For(match, 1).Episode!.Episode);
        Assert.Equal(TitleRole.Unknown, For(match, 2).Role);
        Assert.Contains("only 10 episodes", For(match, 2).Note);
    }

    [Fact]
    public void Guide_running_times_are_only_a_rough_check()
    {
        var disc = Build.Disc(Build.Title(0, "0:44:00"), Build.Title(1, "0:43:10"));
        var halfHourDisc = Build.Disc(Build.Title(0, "0:22:00"), Build.Title(1, "0:21:10"));

        // TVmaze gives 60-minute slots; 44-minute episodes fit one.
        Assert.Null(EpisodeMatcher.CheckRuntimes(EpisodeMatcher.Assign(disc, new EpisodeNumber(2, 1), Season2Guide()), Season2Guide(), 2));
        var warning = EpisodeMatcher.CheckRuntimes(EpisodeMatcher.Assign(halfHourDisc, new EpisodeNumber(2, 1), Season2Guide()), Season2Guide(), 2);
        Assert.Contains("about 60 minutes", warning);
        Assert.Contains("about 22", warning);
    }

    // ---- TheDiscDB ----

    private static KnownTitle Known(int index, string source, string length, string type, string name, string? season = null, string? episode = null, long size = 0) =>
        new(index, source, "", Build.Length(length), size, type, name, season, episode);

    private static KnownDisc SeriesEntry(params KnownTitle[] titles) =>
        new(new FilmTitle("Quillfeather Bay", 2011, null), "Series", "Season 1", 2, "Disc 2", "Blu-ray", "0000", titles);

    [Fact]
    public void Names_episodes_and_extras_from_a_TheDiscDB_series_entry_by_playlist_not_title_number()
    {
        // TheDiscDB's title numbers count a short title this scan skipped, so they're one off.
        var disc = Build.Disc(
            Build.Title(0, "0:44:10"),
            Build.Title(1, "0:43:02"),
            Build.Title(2, "1:27:12"),
            Build.Title(3, "0:12:40"),
            Build.Title(4, "0:02:10"));
        var entry = SeriesEntry(
            Known(0, "00099.mpls", "0:00:05", "", ""),
            Known(1, "00000.mpls", "0:44:10", "Episode", "Fog Signal", "1", "3"),
            Known(2, "00001.mpls", "0:43:02", "Episode", "Salt and Iron", "1", "4"),
            Known(3, "00002.mpls", "1:27:12", "Episode", "Wreckers", "1", "5-6"),
            Known(4, "00003.mpls", "0:12:40", "DeletedScene", "Deleted Scenes"),
            Known(5, "00009.mpls", "0:05:00", "Trailer", "Season Trailer"));

        var match = EpisodeMatcher.Match(disc, entry, TimeSpan.FromSeconds(10))!;

        Assert.Equal(NameSource.TheDiscDb, match.Source);
        Assert.Equal(new EpisodeNumber(1, 3), For(match, 0).Episode);
        Assert.Equal("Fog Signal", For(match, 0).Extra!.Title);
        Assert.Equal(new EpisodeNumber(1, 4), For(match, 1).Episode);
        Assert.Equal(new EpisodeNumber(1, 5, 6), For(match, 2).Episode);
        Assert.Equal(TitleRole.Extra, For(match, 3).Role);
        Assert.Equal(ExtraKind.DeletedScenes, For(match, 3).Extra!.Kind);
        Assert.Equal(TitleRole.Unknown, For(match, 4).Role);
        Assert.Equal(2, match.Listed.Count);
        Assert.Equal("Season Trailer", Assert.Single(match.NotFound).Title);
    }

    [Fact]
    public void An_entry_whose_episodes_arent_on_the_disc_isnt_used()
    {
        var disc = Build.Disc(Build.Title(0, "0:44:10"), Build.Title(1, "0:12:40"));
        var entry = SeriesEntry(
            Known(0, "00050.mpls", "0:51:00", "Episode", "Pilot", "1", "1"),
            Known(1, "00001.mpls", "0:12:40", "Featurette", "Making It"));

        Assert.Null(EpisodeMatcher.Match(disc, entry));
    }

    [Theory]
    [InlineData("1", "3", 1, 3, null)]
    [InlineData("01", "03", 1, 3, null)]
    [InlineData("1", "3-4", 1, 3, 4)]
    [InlineData("2", "3, 4", 2, 3, 4)]
    [InlineData("0", "1", 0, 1, null)]
    public void Reads_TheDiscDBs_season_and_episode(string season, string episode, int s, int e, int? last)
    {
        Assert.Equal(new EpisodeNumber(s, e, last), EpisodeMatcher.EpisodeOf(Known(0, "", "0:44:00", "Episode", "", season, episode)));
    }

    [Fact]
    public void An_episode_without_numbers_is_named_as_an_extra()
    {
        Assert.Null(EpisodeMatcher.EpisodeOf(Known(0, "", "0:44:00", "Episode", "Pilot", null, "1")));
        Assert.Null(EpisodeMatcher.EpisodeOf(Known(0, "", "0:44:00", "Episode", "Pilot", "1", null)));
        Assert.Null(EpisodeMatcher.EpisodeOf(Known(0, "", "0:44:00", "Extra", "Pilot", "1", "1")));
    }

    [Fact]
    public void TheDiscDBs_answer_for_a_series_carries_its_seasons_and_episodes()
    {
        const string answer = """
            {"data":{"mediaItems":{"nodes":[{"title":"Quillfeather Bay","year":2011,"type":"Series","releases":[{"title":"Season 1","discs":[
              {"index":2,"name":"Disc 2","format":"Blu-ray","contentHash":"0123456789ABCDEF0123456789ABCDEF","titles":[
                {"index":0,"sourceFile":"00000.mpls","segmentMap":"1","duration":"0:44:10","size":9000000000,"itemType":"Episode","description":"Fog Signal","season":"1","episode":"3"},
                {"index":1,"sourceFile":"00003.mpls","segmentMap":"4","duration":"0:12:40","size":2000000000,"itemType":"DeletedScene","description":"Deleted Scenes","season":null,"episode":null}
              ]}]}]}]}}}
            """;

        var known = Assert.Single(TheDiscDbClient.Parse(answer, ["0123456789ABCDEF0123456789ABCDEF"]));

        Assert.True(known.IsSeries);
        Assert.Equal("Quillfeather Bay (2011)", known.Film.DisplayName);
        Assert.Equal(new EpisodeNumber(1, 3), EpisodeMatcher.EpisodeOf(known.Titles[0]));
    }

    // ---- The disc's label ----

    [Theory]
    [InlineData("QUILLFEATHER_BAY_S2_D1", "Quillfeather Bay", 2)]
    [InlineData("QUILLFEATHER_BAY_SEASON_3_DISC_2", "Quillfeather Bay", 3)]
    [InlineData("QUILLFEATHER_BAY_S2D1", "Quillfeather Bay", 2)]
    [InlineData("QUILLFEATHER_BAY", "Quillfeather Bay", null)]
    [InlineData("SPIDERS_DISC_1", "Spiders", null)]
    public void Reads_the_show_and_season_from_the_disc_label(string label, string show, int? season)
    {
        Assert.Equal((show, season), TvDiscLabel.Read(label));
    }
}
