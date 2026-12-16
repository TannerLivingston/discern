using Extras.Core.Settings;

namespace Extras.Core.Tests.Settings;

/// <summary>Remembering, per library folder, whether it holds films or TV shows. Made-up paths.</summary>
public sealed class LibraryKindTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("library-kinds-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData("/Volumes/media/TV Shows", LibraryKind.TvShows)]
    [InlineData("/Volumes/media/tv", LibraryKind.TvShows)]
    [InlineData("/Volumes/media/Series/", LibraryKind.TvShows)]
    [InlineData(@"Z:\Television", LibraryKind.TvShows)]
    [InlineData("/Volumes/media/Shows", LibraryKind.TvShows)]
    [InlineData("/Volumes/media/Movies", LibraryKind.Films)]
    [InlineData("/Volumes/media/Films", LibraryKind.Films)]
    [InlineData("/Volumes/media/Showcase Films", LibraryKind.Films)]
    public void Guesses_from_the_folders_name(string folder, LibraryKind expected)
    {
        Assert.Equal(expected, AppSettings.GuessKind(folder));
    }

    [Fact]
    public void Unasked_folders_have_no_kind_and_the_current_one_falls_back_to_the_guess()
    {
        var settings = new AppSettings();
        settings.UseLibrary("/Volumes/media/TV Shows");

        Assert.Null(settings.KindOf("/Volumes/media/TV Shows"));
        Assert.Equal(LibraryKind.TvShows, settings.CurrentKind);
    }

    [Fact]
    public void Remembers_each_folders_kind_and_survives_a_reload()
    {
        var store = new SettingsStore(_directory);
        var settings = new AppSettings();
        settings.SetKind("/Volumes/media/Movies", LibraryKind.Films);
        settings.SetKind("/Volumes/media/Kids", LibraryKind.TvShows);
        store.Save(settings);

        var loaded = store.Load();

        Assert.Equal(LibraryKind.Films, loaded.KindOf("/Volumes/media/Movies"));
        Assert.Equal(LibraryKind.TvShows, loaded.KindOf("/Volumes/media/Kids/"));
        Assert.Contains("\"TvShows\"", File.ReadAllText(store.FilePath));
    }

    [Fact]
    public void Changing_a_folders_kind_replaces_the_old_one()
    {
        var settings = new AppSettings();
        settings.SetKind("/Volumes/media/Kids", LibraryKind.Films);
        settings.SetKind("/Volumes/media/Kids/", LibraryKind.TvShows);

        Assert.Single(settings.LibraryKinds);
        Assert.Equal(LibraryKind.TvShows, settings.KindOf("/Volumes/media/Kids"));
    }

    [Fact]
    public void A_kind_it_doesnt_know_counts_as_not_asked()
    {
        File.WriteAllText(Path.Combine(_directory, "settings.json"), """{ "LibraryKinds": { "/Volumes/media/Kids": "Cartoons" }, "MinLengthSeconds": 30 }""");

        var settings = new SettingsStore(_directory).Load();

        Assert.Null(settings.KindOf("/Volumes/media/Kids"));
        Assert.Equal(30, settings.MinLengthSeconds);
    }
}
