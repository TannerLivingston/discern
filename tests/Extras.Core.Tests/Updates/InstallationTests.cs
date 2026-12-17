using Extras.Core.Updates;

namespace Extras.Core.Tests.Updates;

public class InstallationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("discern-install-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_release_build_updates_itself()
    {
        var installed = Installation.Describe(Path.Combine(_folder, "discern"), _folder);

        Assert.Equal(InstallKind.UpdatesItself, installed.Kind);
        Assert.True(installed.UpdatesItself);
        Assert.Null(installed.UpdateCommand);
    }

    [Fact]
    public void A_build_from_source_has_discern_dll_beside_it()
    {
        File.WriteAllText(Path.Combine(_folder, "discern.dll"), "");

        Assert.Equal(InstallKind.FromSource, Installation.Describe(Path.Combine(_folder, "discern"), _folder).Kind);
    }

    [Theory]
    [InlineData("/usr/local/share/dotnet/dotnet")]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe")]
    [InlineData(null)]
    public void Running_through_dotnet_is_from_source(string? processPath) =>
        Assert.Equal(InstallKind.FromSource, Installation.Describe(processPath, _folder).Kind);

    [Theory]
    [InlineData("/opt/homebrew/Cellar/discern/0.2.0/bin/discern", InstallKind.Homebrew, "brew upgrade discern")]
    [InlineData("/usr/local/Cellar/discern/0.2.0/bin/discern", InstallKind.Homebrew, "brew upgrade discern")]
    [InlineData("/home/linuxbrew/.linuxbrew/bin/discern", InstallKind.Homebrew, "brew upgrade discern")]
    [InlineData("/home/linuxbrew/.linuxbrew/Cellar/discern/0.2.0/bin/discern", InstallKind.Homebrew, "brew upgrade discern")]
    [InlineData("/Users/someone/homebrew/Cellar/discern/0.2.0/bin/discern", InstallKind.Homebrew, "brew upgrade discern")]
    [InlineData(@"C:\Users\someone\AppData\Local\Microsoft\WinGet\Packages\Discern_Microsoft.Winget.Source\discern.exe", InstallKind.Winget, "winget upgrade discern")]
    [InlineData(@"C:\Users\someone\AppData\Local\Microsoft\WinGet\Packages\Someone.Discern_Microsoft.Winget.Source_8wekyb3d8bbwe\discern.exe", InstallKind.Winget, "winget upgrade discern")]
    [InlineData(@"C:\Users\someone\AppData\Local\Microsoft\WinGet\Links\discern.exe", InstallKind.Winget, "winget upgrade discern")]
    [InlineData(@"C:\Program Files\WinGet\Packages\Someone.Discern_Microsoft.Winget.Source_8wekyb3d8bbwe\discern.exe", InstallKind.Winget, "winget upgrade discern")]
    [InlineData(@"C:\Program Files\WinGet\Links\discern.exe", InstallKind.Winget, "winget upgrade discern")]
    [InlineData(@"C:\Users\someone\scoop\apps\discern\current\discern.exe", InstallKind.Scoop, "scoop update discern")]
    public void A_package_managers_copy_is_left_to_it(string processPath, InstallKind kind, string command)
    {
        var installed = Installation.Describe(processPath, _folder);

        Assert.Equal(kind, installed.Kind);
        Assert.False(installed.UpdatesItself);
        Assert.Equal(command, installed.UpdateCommand);
    }

    [Theory]
    [InlineData("/Users/someone/.local/bin/discern")]
    [InlineData(@"C:\Users\someone\AppData\Local\Programs\Discern\discern.exe")]
    [InlineData("/Users/someone/Downloads/discern")]
    public void The_install_scripts_copy_updates_itself(string processPath) =>
        Assert.Equal(InstallKind.UpdatesItself, Installation.Describe(processPath, _folder).Kind);
}
