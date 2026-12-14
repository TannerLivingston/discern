using Extras.Core.Paths;

namespace Extras.Core.Tests.Paths;

public class PathInputTests
{
    private const string Home = "/Users/someone";

    [Theory]
    [InlineData(@"/Volumes/media/My\ Movies ", "/Volumes/media/My Movies")] // macOS Terminal drag-and-drop
    [InlineData("'/Volumes/media/My Movies'", "/Volumes/media/My Movies")] // iTerm drag-and-drop
    [InlineData("\"/Volumes/media/Movies/\"", "/Volumes/media/Movies")]
    [InlineData(@"/Volumes/media/Rock\ \&\ Roll", "/Volumes/media/Rock & Roll")]
    [InlineData("file:///Volumes/media/My%20Movies/", "/Volumes/media/My Movies")]
    [InlineData("~", Home)]
    [InlineData("~/Movies", Home + "/Movies")]
    [InlineData("/", "/")]
    public void Unix_paths(string input, string expected)
    {
        Assert.Equal(expected, PathInput.Normalize(input, isWindows: false, Home));
    }

    [Theory]
    [InlineData("\"D:\\My Movies\" ", @"D:\My Movies")] // Windows Terminal drag-and-drop
    [InlineData(@"\\nas\media\Movies\", @"\\nas\media\Movies")]
    [InlineData(@"C:\", @"C:\")]
    public void Windows_paths_keep_their_backslashes(string input, string expected)
    {
        Assert.Equal(expected, PathInput.Normalize(input, isWindows: true, Home));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    public void Blank_input_means_no_path(string? input)
    {
        Assert.Null(PathInput.Normalize(input, isWindows: false, Home));
    }
}
