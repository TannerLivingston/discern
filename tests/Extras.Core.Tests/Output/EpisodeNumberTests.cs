using Extras.Core.Output;

namespace Extras.Core.Tests.Output;

public class EpisodeNumberTests
{
    [Theory]
    [InlineData("S01E03", 1, 3, null)]
    [InlineData("s1e3", 1, 3, null)]
    [InlineData("S01E03-E04", 1, 3, 4)]
    [InlineData("S01E03E04", 1, 3, 4)]
    [InlineData("S01E03-04", 1, 3, 4)]
    [InlineData("S00E01", 0, 1, null)]
    [InlineData(" 2x07 ", 2, 7, null)]
    public void Reads_what_someone_typed(string text, int season, int episode, int? last)
    {
        Assert.True(EpisodeNumber.TryParse(text, out var number));
        Assert.Equal(new EpisodeNumber(season, episode, last), number);
    }

    [Fact]
    public void A_bare_number_is_an_episode_of_the_season_given()
    {
        Assert.True(EpisodeNumber.TryParse("5", out var number, defaultSeason: 2));
        Assert.Equal(new EpisodeNumber(2, 5), number);
        Assert.False(EpisodeNumber.TryParse("5", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("episode three")]
    [InlineData("S01")]
    [InlineData("S01E03 and more")]
    public void Refuses_anything_else(string text)
    {
        Assert.False(EpisodeNumber.TryParse(text, out _));
    }

    [Theory]
    [InlineData("Example Show (2005) S01E03 Fog Signal", "S01E03")]
    [InlineData("Example Show (2005) - s01e03 - 24 Hours", "S01E03")]
    [InlineData("Example Show S02E05-E06", "S02E05-E06")]
    [InlineData("Example Show (2005) S02E05E06", "S02E05-E06")]
    [InlineData("example.show.1x04.hdtv", "S01E04")]
    public void Finds_the_numbers_in_a_file_name(string fileName, string code)
    {
        Assert.Equal(code, Assert.Single(EpisodeNumber.FindIn(fileName)).Code);
    }

    [Fact]
    public void A_file_name_without_numbers_has_none()
    {
        Assert.Empty(EpisodeNumber.FindIn("Making the Season"));
        Assert.Empty(EpisodeNumber.FindIn("Example Show (2005)"));
    }

    [Fact]
    public void Codes_and_ranges()
    {
        var two = new EpisodeNumber(1, 3, 4);

        Assert.Equal("S01E03-E04", two.Code);
        Assert.Equal(2, two.Count);
        Assert.True(two.Covers(1, 4));
        Assert.False(two.Covers(2, 4));
        Assert.True(two.Overlaps(new EpisodeNumber(1, 4)));
        Assert.False(two.Overlaps(new EpisodeNumber(1, 5)));
        Assert.Equal(new EpisodeNumber(1, 7, 8), two.StartingAt(7));
        Assert.True(new EpisodeNumber(0, 1).IsSpecial);
    }
}
