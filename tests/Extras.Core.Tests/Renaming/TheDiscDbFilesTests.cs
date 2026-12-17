using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Tests.Matching;
using Extras.Core.Tests.TheDiscDb;
using Extras.Core.TheDiscDb;

namespace Extras.Core.Tests.Renaming;

/// <summary>
/// Files ripped earlier, named from TheDiscDB by their lengths and sizes. Uses TheDiscDB's real
/// answer for E.T., which lists the discs of two releases (2022 4K: Blu-ray and 4K; 2012: Blu-ray
/// and DVD). The 2022 Blu-ray and 4K disc share the extras (some with almost the same size), but
/// the film's size differs by half.
/// </summary>
public class TheDiscDbFilesTests
{
    private static IReadOnlyList<KnownDisc> EtRelease() => TheDiscDbClient.Parse(TheDiscDbClientTests.EtAnswer, hashes: null);

    private static DiscTitle File(int index, string length, long size) =>
        new(index, Build.Length(length), 0, size, "", "", $"title_t{index:00}.mkv", "3840x2160");

    private static DiscInfo Folder(params DiscTitle[] files) => new("E_T_", "E_T_", "", files);

    [Fact]
    public void Reading_a_search_answer_keeps_every_disc()
    {
        Assert.Equal(4, EtRelease().Count);
    }

    [Fact]
    public void Names_files_from_the_4K_disc_by_length_and_size_even_with_languages_left_out()
    {
        // The film without its other-language audio, a little smaller than TheDiscDB's size; two extras as recorded.
        var files = Folder(
            File(0, "1:54:29", 52_000_000_000),
            File(1, "0:53:45", 6_088_353_792),
            File(2, "0:10:04", 1_100_000_000),
            File(3, "0:00:12", 9_000_000));

        var (disc, match) = TheDiscDbMatcher.MatchFiles(files, EtRelease()).First();

        Assert.Equal("4K", disc.DiscName);
        Assert.Equal(NameSource.TheDiscDb, match.Source);
        Assert.Equal(TitleRole.Film, match.Titles[0].Role);
        Assert.Equal("The E.T. Journals", match.Titles[1].Extra!.Title);
        Assert.Equal("The Music of E.T. - A Discussion with John Williams", match.Titles[2].Extra!.Title);
        Assert.Equal(TitleRole.Unknown, match.Titles[3].Role);
    }

    [Fact]
    public void The_film_s_size_tells_the_Blu_ray_from_the_4K_disc()
    {
        var files = Folder(File(0, "1:54:28", 28_000_000_000), File(1, "0:10:20", 346_392_576));

        var matches = TheDiscDbMatcher.MatchFiles(files, EtRelease());

        Assert.Equal("Blu-ray", matches[0].Disc.DiscName);
        Assert.Equal(TitleRole.Film, matches[0].Match.Titles[0].Role);
        Assert.Equal("Marketing E.T", matches[0].Match.Titles[1].Extra!.Title);
    }

    [Fact]
    public void Files_of_the_right_lengths_but_far_too_small_are_not_that_disc()
    {
        // A DVD of the same film: same lengths, a fraction of the size.
        var files = Folder(File(0, "1:54:29", 7_500_000_000), File(1, "0:53:45", 1_200_000_000));

        Assert.Empty(TheDiscDbMatcher.MatchFiles(files, EtRelease()));
    }

    [Fact]
    public void Files_bigger_than_TheDiscDB_records_are_not_that_disc()
    {
        var files = Folder(File(0, "0:53:45", 9_000_000_000));

        Assert.Empty(TheDiscDbMatcher.MatchFiles(files, EtRelease()));
    }

    [Fact]
    public void Extras_ripped_without_the_film_are_still_named()
    {
        var files = Folder(File(5, "0:17:56", 2_036_545_536), File(6, "0:01:55", 215_924_736));

        var (disc, match) = TheDiscDbMatcher.MatchFiles(files, EtRelease()).First();

        Assert.Equal("4K", disc.DiscName);
        Assert.Equal("The E.T. Reunion", match.Titles[0].Extra!.Title);
        Assert.Equal("Theatrical Trailer", match.Titles[1].Extra!.Title);
        Assert.DoesNotContain(match.Titles, t => t.Role == TitleRole.Film);
    }

    [Fact]
    public void A_disc_is_offered_only_when_at_least_half_the_files_line_up()
    {
        var files = Folder(
            File(0, "0:53:45", 6_088_353_792),
            File(1, "0:31:00", 2_000_000_000),
            File(2, "0:41:00", 3_000_000_000),
            File(3, "0:44:00", 3_000_000_000));

        Assert.Empty(TheDiscDbMatcher.MatchFiles(files, EtRelease()));
    }
}
