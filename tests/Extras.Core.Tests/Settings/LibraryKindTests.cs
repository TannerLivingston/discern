using Extras.Core.Settings;

namespace Extras.Core.Tests.Settings;

/// <summary>Remembering, per library folder, whether it holds films or TV shows. Made-up paths.</summary>
public sealed class LibraryKindTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("library-kinds-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData("/Volumes/NAS/TV Shows", LibraryKind.TvShows)]
    [InlineData("/Volumes/NAS/tv", LibraryKind.TvShows)]
    [InlineData("/Volumes/NAS/Series/", LibraryKind.TvShows)]
    [InlineData(@"Z:\Television", LibraryKind.TvShows)]
    [InlineData("/Volumes/NAS/Shows", LibraryKind.TvShows)]
    [InlineData("/Volumes/NAS/Movies", LibraryKind.Films)]
    [InlineData("/Volumes/NAS/Films", LibraryKind.Films)]
    [InlineData("/Volumes/NAS/Showcase Films", LibraryKind.Films)]
    public void Guesses_from_the_folders_name(string folder, LibraryKind expected)
    {
        Assert.Equal(expected, AppSettings.GuessKind(folder));
    }

    [Fact]
    public void Unasked_folders_have_no_kind_and_the_current_one_falls_back_to_the_guess()
    {
        var settings = new AppSettings();
        settings.UseLibrary("/Volumes/NAS/TV Shows");

        Assert.Null(settings.KindOf("/Volumes/NAS/TV Shows"));
        Assert.Equal(LibraryKind.TvShows, settings.CurrentKind);
    }

    [Fact]
    public void Remembers_each_folders_kind_and_survives_a_reload()
    {
        var store = new SettingsStore(_directory);
        var settings = new AppSettings();
        settings.SetKind("/Volumes/NAS/Movies", LibraryKind.Films);
        settings.SetKind("/Volumes/NAS/Kids", LibraryKind.TvShows);
        store.Save(settings);

        var loaded = store.Load();

        Assert.Equal(LibraryKind.Films, loaded.KindOf("/Volumes/NAS/Movies"));
        Assert.Equal(LibraryKind.TvShows, loaded.KindOf("/Volumes/NAS/Kids/"));
        Assert.Contains("\"TvShows\"", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void Changing_a_folders_kind_replaces_the_old_one()
    {
        var settings = new AppSettings();
        settings.SetKind("/Volumes/NAS/Kids", LibraryKind.Films);
        settings.SetKind("/Volumes/NAS/Kids/", LibraryKind.TvShows);

        Assert.Single(settings.LibraryKinds);
        Assert.Equal(LibraryKind.TvShows, settings.KindOf("/Volumes/NAS/Kids"));
    }

    [Fact]
    public void A_kind_it_doesnt_know_counts_as_not_asked()
    {
        File.WriteAllText(Path.Combine(_directory, "settings.json"), """{ "LibraryKinds": { "/Volumes/NAS/Kids": "Cartoons" }, "MinLengthSeconds": 30 }""");

        var settings = new SettingsStore(_directory).Load();

        Assert.Null(settings.KindOf("/Volumes/NAS/Kids"));
        Assert.Equal(30, settings.MinLengthSeconds);
    }
}
