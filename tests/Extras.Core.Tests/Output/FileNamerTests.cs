using Extras.Core.DvdCompare;
using Extras.Core.Output;

namespace Extras.Core.Tests.Output;

public class FileNamerTests
{
    [Theory]
    [InlineData("\"An Ageless Epic\" featurette", "An Ageless Epic")]
    [InlineData("Featurette Two", "Two")]
    [InlineData("Aurvandil's Speech", "Aurvandil's Speech")]
    [InlineData("Amleth’s Journey", "Amleth's Journey")]
    [InlineData("‘Quoted’ Title", "Quoted Title")]
    [InlineData("Amleth�s Journey", "Amleths Journey")]
    [InlineData("Design Gallery (17 pages)", "Design Gallery")]
    [InlineData("The Thing (1982) Retrospective", "The Thing (1982) Retrospective")]
    [InlineData("The Film (2160p)", "The Film")]
    [InlineData("Remastered (1080p HD)", "Remastered")]
    [InlineData("Star Wars: Behind the Magic", "Star Wars - Behind the Magic")]
    [InlineData("What? Why* <Now>", "What Why Now")]
    [InlineData("And Then...", "And Then")]
    [InlineData("Marketing E.T.", "Marketing E.T")] // not "Marketing E.T..mkv"
    [InlineData("   ", "")]
    public void Cleans_titles_for_display_and_file_names(string title, string expected)
    {
        Assert.Equal(expected, FileNamer.CleanTitle(title));
    }

    [Theory]
    [InlineData("CON", "CON_")]
    [InlineData("nul", "nul_")]
    [InlineData("Console", "Console")]
    public void Avoids_names_windows_reserves(string name, string expected)
    {
        Assert.Equal(expected, FileNamer.ToSafeName(name));
    }

    [Theory]
    [InlineData("The Northman", 2022, "The Northman (2022)")]
    [InlineData("Mission: Impossible", 1996, "Mission - Impossible (1996)")]
    [InlineData("Untitled", null, "Untitled")]
    public void Movie_folder_name_is_title_and_year(string name, int? year, string expected)
    {
        Assert.Equal(expected, FileNamer.MovieFolderName(new FilmTitle(name, year, "DVD")));
    }
}
