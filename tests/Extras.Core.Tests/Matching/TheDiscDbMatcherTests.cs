using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Tests.MakeMkv;
using Extras.Core.Tests.TheDiscDb;
using Extras.Core.TheDiscDb;

namespace Extras.Core.Tests.Matching;

public class TheDiscDbMatcherTests
{
    private static readonly TimeSpan MinimumLength = TimeSpan.FromSeconds(MakeMkvClient.DefaultMinLengthSeconds);

    /// <summary>A real scan of the E.T. 40th anniversary 4K disc (drive details removed).</summary>
    private static async Task<DiscInfo> EtDiscAsync()
    {
        var lines = await File.ReadAllLinesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "et-4k-scan.txt"));
        var scan = await new MakeMkvClient(new FakeMakeMkv { Reply = _ => lines }).ScanAsync(0, null, CancellationToken.None);
        return scan.Disc;
    }

    private static KnownDisc EtEntry() => TheDiscDbClient.Parse(TheDiscDbClientTests.EtAnswer, [TheDiscDbClientTests.EtHash]).Single();

    [Fact]
    public async Task Names_every_title_of_the_real_ET_4K_disc()
    {
        var disc = await EtDiscAsync();

        var match = TheDiscDbMatcher.Match(disc, EtEntry(), MinimumLength)!;

        Assert.Equal(NameSource.TheDiscDb, match.Source);
        Assert.Equal("2022 4K release, disc 2 (4K)", match.Disc);
        Assert.Equal(33, match.Titles.Count);

        var film = Assert.Single(match.Titles, t => t.Role == TitleRole.Film);
        Assert.Equal("00800.mpls", film.Title.SourceFile);
        Assert.Null(film.Cut);

        Assert.Equal("The E.T. Journals", Extra(match, "00302.mpls").Title);
        Assert.Equal("Marketing E.T", Extra(match, "00317.mpls").Title);
        Assert.Equal("The Music of E.T. - A Discussion with John Williams", Extra(match, "00146.m2ts").Title);
        Assert.Equal("The Music of E.T.: A Discussion with John Williams", Extra(match, "00146.m2ts").RawTitle);
        Assert.Equal(ExtraKind.DeletedScenes, Extra(match, "00141.m2ts").Kind);
        Assert.Equal(ExtraKind.Trailers, Extra(match, "00148.m2ts").Kind);
        Assert.Null(Extra(match, "00145.m2ts").Kind);

        // TheDiscDB names 18 extras on this disc, and every one was found.
        Assert.Equal(18, match.Listed.Count);
        Assert.Equal(18, match.ExtrasFound);
        Assert.Empty(match.NotFound);

        // Clips nobody has named stay unidentified.
        Assert.Equal(TitleRole.Unknown, ByFile(match, "00050.mpls").Role);
        Assert.Equal(TitleRole.Unknown, ByFile(match, "00138.m2ts").Role);
    }

    [Fact]
    public async Task The_plan_from_it_ticks_the_film_and_the_named_extras_in_their_folders()
    {
        var match = TheDiscDbMatcher.Match(await EtDiscAsync(), EtEntry(), MinimumLength)!;
        var folder = Path.Combine(Path.GetTempPath(), "library", "E.T. the Extra-Terrestrial (1982)");

        var plan = RipPlan.Create(match, folder);
        var paths = plan.Paths();

        Assert.Equal("00800.mpls", plan.Film!.Title.SourceFile);
        Assert.Equal(Path.Combine(folder, "E.T. the Extra-Terrestrial (1982).mkv"), paths[plan.Film]);
        Assert.Equal(19, plan.Ticked.Count());
        var deleted = plan.Titles.Single(t => t.Title.SourceFile == "00141.m2ts");
        Assert.Equal(Path.Combine(folder, "deleted scenes", "Deleted Scenes.mkv"), paths[deleted]);
        var trailer = plan.Titles.Single(t => t.Title.SourceFile == "00148.m2ts");
        Assert.Equal(Path.Combine(folder, "trailers", "Theatrical Trailer.mkv"), paths[trailer]);
        var marketing = plan.Titles.Single(t => t.Title.SourceFile == "00317.mpls");
        Assert.Equal(Path.Combine(folder, "featurettes", "Marketing E.T.mkv"), paths[marketing]);
        Assert.False(plan.Titles.Single(t => t.Title.SourceFile == "00050.mpls").Ticked);
    }

    [Fact]
    public void Pairs_titles_by_playlist_not_by_title_number()
    {
        // The entry's scan kept short clips, so its title numbers run ahead of this scan's.
        DiscTitle[] titles = [Title(0, "1:40:00", "00800.mpls"), Title(1, "0:12:00", "00101.mpls")];
        var known = Known(
            Entry(0, "0:00:05", "00001.mpls", "", ""),
            Entry(1, "0:00:05", "00002.mpls", "", ""),
            Entry(2, "0:12:00", "00101.mpls", KnownTitle.ExtraType, "Making the Film"),
            Entry(3, "1:40:00", "00800.mpls", KnownTitle.MainMovieType, "Example"));

        var match = TheDiscDbMatcher.Match(Disc(titles), known)!;

        Assert.Equal(TitleRole.Film, match.Titles[0].Role);
        Assert.Equal("Making the Film", match.Titles[1].Extra!.Title);
    }

    [Fact]
    public void The_same_size_and_length_pair_up_even_when_the_playlist_is_named_differently()
    {
        DiscTitle[] titles = [Title(0, "1:40:00", "00800.mpls", size: 40_000_000_000), Title(1, "0:12:00", "00101.mpls(1)", size: 1_234_567)];
        var known = Known(
            Entry(0, "1:40:00", "00800.mpls", KnownTitle.MainMovieType, "Example", size: 40_000_000_000),
            Entry(1, "0:12:00", "00101.mpls", KnownTitle.ExtraType, "Making the Film", size: 1_234_567));

        var match = TheDiscDbMatcher.Match(Disc(titles), known)!;

        Assert.Equal("Making the Film", match.Titles[1].Extra!.Title);
    }

    [Fact]
    public void Length_alone_is_never_enough_to_pair_titles()
    {
        DiscTitle[] titles = [Title(0, "0:00:12", "00050.mpls", size: 100)];
        var known = Known(Entry(0, "0:00:12", "00051.mpls", KnownTitle.ExtraType, "Logo", size: 200));

        Assert.Empty(TheDiscDbMatcher.Pair(titles, known.Titles));
        Assert.Null(TheDiscDbMatcher.Match(Disc(titles), known));
    }

    [Fact]
    public void An_entry_whose_film_isnt_on_the_disc_doesnt_line_up()
    {
        DiscTitle[] titles = [Title(0, "1:40:00", "00900.mpls"), Title(1, "0:12:00", "00101.mpls")];
        var known = Known(
            Entry(0, "1:52:00", "00800.mpls", KnownTitle.MainMovieType, "Example"),
            Entry(1, "0:12:00", "00101.mpls", KnownTitle.ExtraType, "Making the Film"));

        Assert.Null(TheDiscDbMatcher.Match(Disc(titles), known));
    }

    [Fact]
    public void A_main_movie_named_for_a_cut_is_saved_as_another_cut_of_the_film()
    {
        DiscTitle[] titles = [Title(0, "1:57:00", "00800.mpls"), Title(1, "1:57:30", "00801.mpls")];
        var known = Known(
            Entry(0, "1:57:30", "00801.mpls", KnownTitle.MainMovieType, "The Final Cut"),
            Entry(1, "1:57:00", "00800.mpls", KnownTitle.MainMovieType, "Example"));

        var match = TheDiscDbMatcher.Match(Disc(titles), known)!;

        Assert.Equal(TitleRole.Film, match.Titles[0].Role);
        Assert.Null(match.Titles[0].Cut);
        Assert.Equal(TitleRole.Version, match.Titles[1].Role);
        Assert.Equal("The Final Cut", match.Titles[1].Cut!.Label);
    }

    [Fact]
    public void A_second_main_movie_with_the_same_name_or_the_films_length_is_the_film_again()
    {
        DiscTitle[] titles = [Title(0, "1:40:00", "00800.mpls"), Title(1, "1:40:00", "00801.mpls"), Title(2, "1:40:10", "00802.mpls")];
        var known = Known(
            Entry(0, "1:40:00", "00800.mpls", KnownTitle.MainMovieType, "Example"),
            Entry(1, "1:40:00", "00801.mpls", KnownTitle.MainMovieType, "EXAMPLE"),
            Entry(2, "1:40:10", "00802.mpls", "", ""));

        var match = TheDiscDbMatcher.Match(Disc(titles), known)!;

        Assert.Equal([TitleRole.Film, TitleRole.Duplicate, TitleRole.Duplicate], match.Titles.Select(t => t.Role));
    }

    [Fact]
    public void Named_titles_shorter_than_the_scan_looks_for_dont_count_as_missing()
    {
        DiscTitle[] titles = [Title(0, "1:40:00", "00800.mpls")];
        var known = Known(
            Entry(0, "1:40:00", "00800.mpls", KnownTitle.MainMovieType, "Example"),
            Entry(1, "0:00:07", "00010.mpls", KnownTitle.TrailerType, "Teaser"),
            Entry(2, "0:03:00", "00011.mpls", KnownTitle.TrailerType, "Trailer"));

        var match = TheDiscDbMatcher.Match(Disc(titles), known, MinimumLength)!;

        Assert.Equal(2, match.Listed.Count);
        Assert.Equal(["Trailer"], match.NotFound.Select(e => e.Title));
    }

    private static ListedExtra Extra(MatchResult match, string sourceFile)
    {
        var title = ByFile(match, sourceFile);
        Assert.Equal(TitleRole.Extra, title.Role);
        return title.Extra!;
    }

    private static TitleMatch ByFile(MatchResult match, string sourceFile) => match.Titles.Single(t => t.Title.SourceFile == sourceFile);

    private static DiscInfo Disc(params DiscTitle[] titles) => new("Example", "EXAMPLE", "Blu-ray disc", titles);

    private static DiscTitle Title(int index, string duration, string sourceFile, long size = 0) =>
        new(index, TimeSpan.Parse(duration), 1, size, sourceFile, "", $"title_t{index:00}.mkv", "1920x1080");

    private static KnownDisc Known(params KnownTitle[] titles) =>
        new(new FilmTitle("Example", 2001, null), "Movie", "2020 Blu-ray", 1, "Blu-ray", "Blu-ray", "ABC", titles);

    [Theory]
    [InlineData("Featurette", ExtraKind.Featurettes)]
    [InlineData("Interview", ExtraKind.Interviews)]
    [InlineData("Scene", ExtraKind.Scenes)]
    [InlineData("Short", ExtraKind.Shorts)]
    [InlineData("Other", ExtraKind.Other)]
    [InlineData("DeletedScene", ExtraKind.DeletedScenes)]
    [InlineData("trailer", ExtraKind.Trailers)]
    public void TheDiscDBs_types_go_in_their_Jellyfin_folders(string type, ExtraKind kind)
    {
        Assert.Equal(kind, TheDiscDbMatcher.KindFor(type));
    }

    [Theory]
    [InlineData("Extra")]
    [InlineData("Music")]
    [InlineData("")]
    public void A_plain_extra_is_sorted_by_its_name(string type)
    {
        Assert.Null(TheDiscDbMatcher.KindFor(type));
    }

    [Fact]
    public void An_unnamed_title_of_a_newer_type_is_called_by_its_type()
    {
        var disc = Build.Disc(Build.Title(0, "1:40:00"), Build.Title(1, "0:06:00"));
        var known = Known([Entry(0, "1:40:00", "00000.mpls", "MainMovie", "Example"), Entry(1, "0:06:00", "00001.mpls", "Interview", "")]);

        var match = TheDiscDbMatcher.Match(disc, known)!;

        var extra = match.Titles.Single(t => t.Title.Index == 1).Extra!;
        Assert.Equal("Interview", extra.Title);
        Assert.Equal(ExtraKind.Interviews, extra.Kind);
    }

    private static KnownTitle Entry(int index, string duration, string sourceFile, string type, string name, long size = 0) =>
        new(index, sourceFile, "", TimeSpan.Parse(duration), size, type, name, null, null);
}
