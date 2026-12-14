using Extras.Core.DvdCompare;

namespace Extras.Core.Tests.DvdCompare;

public class FilmTitleTests
{
    [Theory]
    [InlineData("Northman (The) (Blu-ray 4K) (2022)", "The Northman", 2022, "Blu-ray 4K")]
    [InlineData("Alien (DVD) (1979)", "Alien", 1979, "DVD")]
    [InlineData("Quiet Place (A) (Blu-ray) (2018)", "A Quiet Place", 2018, "Blu-ray")]
    [InlineData("American Tail (An) (DVD) (1986)", "An American Tail", 1986, "DVD")]
    [InlineData("Some Film (Director's Cut) (DVD) (2001)", "Some Film (Director's Cut)", 2001, "DVD")]
    [InlineData("Stacked (Blu-ray) (3D) (2010)", "Stacked", 2010, "Blu-ray 3D")]
    [InlineData("No Year (DVD)", "No Year", null, "DVD")]
    [InlineData("  Spaced   Out  (1999) ", "Spaced Out", 1999, null)]
    public void Parses_dvdcompare_titles(string raw, string name, int? year, string? format)
    {
        Assert.Equal(new FilmTitle(name, year, format), FilmTitle.Parse(raw));
    }

    [Fact]
    public void Display_name_includes_the_year_when_known()
    {
        Assert.Equal("The Northman (2022)", new FilmTitle("The Northman", 2022, null).DisplayName);
        Assert.Equal("Untitled", new FilmTitle("Untitled", null, null).DisplayName);
    }

    [Theory]
    [InlineData("Apollo 13 (1995)", "DVD")]
    [InlineData("Apollo 13 (Blu-ray) (1995)", "Blu-ray")]
    [InlineData("Apollo 13 (HD DVD) (1995)", "HD DVD")]
    public void Untagged_entries_are_dvds(string raw, string format)
    {
        Assert.Equal(format, FilmTitle.Parse(raw).DiscFormat);
    }

    [Theory]
    [InlineData("The Northman", "Northman")]
    [InlineData("  a   quiet place ", "quiet place")]
    [InlineData("An American Tail", "American Tail")]
    [InlineData("Theory of Everything", "Theory of Everything")]
    [InlineData("Alien", "Alien")]
    [InlineData("A", "A")]
    public void Search_query_drops_a_leading_article(string typed, string query)
    {
        Assert.Equal(query, FilmTitle.ToSearchQuery(typed));
    }
}
