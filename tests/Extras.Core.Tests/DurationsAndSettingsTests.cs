using Extras.Core.Output.MediaServers;
using Extras.Core.Settings;

namespace Extras.Core.Tests;

public class DurationsTests
{
    [Theory]
    [InlineData("12:28", 0, 12, 28)]
    [InlineData("0:33", 0, 0, 33)]
    [InlineData("83:45", 1, 23, 45)]
    [InlineData("1:02:03", 1, 2, 3)]
    [InlineData(" 0:12:28 ", 0, 12, 28)]
    public void Parses_running_times(string text, int hours, int minutes, int seconds)
    {
        Assert.True(Durations.TryParse(text, out var duration));
        Assert.Equal(new TimeSpan(hours, minutes, seconds), duration);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("0:60")]
    [InlineData("1:60:00")]
    [InlineData("a:bc")]
    [InlineData("-1:30")]
    [InlineData("1:2:3:4")]
    public void Rejects_anything_else(string? text)
    {
        Assert.False(Durations.TryParse(text, out _));
    }

    [Theory]
    [InlineData(0, 12, 28, "12:28")]
    [InlineData(0, 0, 5, "0:05")]
    [InlineData(1, 2, 3, "1:02:03")]
    public void Formats_running_times(int hours, int minutes, int seconds, string expected)
    {
        Assert.Equal(expected, Durations.Format(new TimeSpan(hours, minutes, seconds)));
    }
}

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        Assert.Null(new SettingsStore(_directory).Load().LibraryFolder);
    }

    [Fact]
    public void Saved_settings_load_back()
    {
        var store = new SettingsStore(_directory);
        store.Save(new AppSettings { LibraryFolder = "/Volumes/NAS/Movies" });

        Assert.Equal("/Volumes/NAS/Movies", new SettingsStore(_directory).Load().LibraryFolder);
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    [Fact]
    public void Recent_library_folders_are_saved()
    {
        var store = new SettingsStore(_directory);
        var settings = new AppSettings();
        settings.UseLibrary("/Volumes/NAS/Movies");
        settings.UseLibrary("/Volumes/NAS/TV Shows");
        store.Save(settings);

        Assert.DoesNotContain("OtherLibraries", File.ReadAllText(store.FilePath));
        var loaded = store.Load();
        Assert.Equal("/Volumes/NAS/TV Shows", loaded.LibraryFolder);
        Assert.Equal(["/Volumes/NAS/TV Shows", "/Volumes/NAS/Movies"], loaded.RecentLibraryFolders);
    }

    [Fact]
    public void The_media_server_is_saved_by_name()
    {
        var store = new SettingsStore(_directory);
        store.Save(new AppSettings { MediaServer = MediaServer.Plex });

        Assert.Contains("\"MediaServer\": \"Plex\"", File.ReadAllText(store.FilePath));
        var loaded = store.Load();
        Assert.Equal(MediaServer.Plex, loaded.MediaServer);
        Assert.Same(MediaServerProfile.Plex, loaded.MediaServerProfile);
    }

    [Fact]
    public void Settings_from_before_media_servers_have_none_chosen_and_are_laid_out_for_Jellyfin()
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(_directory);
        File.WriteAllText(store.FilePath, """{ "LibraryFolder": "/Volumes/NAS/Movies", "RecentLibraryFolders": ["/Volumes/NAS/Movies"] }""");

        var loaded = store.Load();

        Assert.Null(loaded.MediaServer);
        Assert.Same(MediaServerProfile.Jellyfin, loaded.MediaServerProfile);
    }

    [Theory]
    [InlineData("\"kodi\"", MediaServer.Kodi)]
    [InlineData("\"Infuse\"", null)]
    [InlineData("\"2\"", null)]
    [InlineData("\"Emby, Plex\"", null)]
    [InlineData("{ \"Name\": \"Plex\" }", null)]
    [InlineData("2", null)]
    [InlineData("null", null)]
    public void An_unknown_media_server_counts_as_not_chosen_without_losing_other_settings(string json, MediaServer? expected)
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(_directory);
        File.WriteAllText(store.FilePath, $$"""{ "LibraryFolder": "/Volumes/NAS/Movies", "MediaServer": {{json}} }""");

        var loaded = store.Load();

        Assert.Equal(expected, loaded.MediaServer);
        Assert.Equal("/Volumes/NAS/Movies", loaded.LibraryFolder);
    }

    [Fact]
    public void Older_settings_with_only_a_library_folder_are_upgraded()
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(_directory);
        File.WriteAllText(store.FilePath, """{ "LibraryFolder": "/Volumes/NAS/movies" }""");

        var loaded = store.Load();

        Assert.Equal(["/Volumes/NAS/movies"], loaded.RecentLibraryFolders);
        Assert.Empty(loaded.OtherLibraries);
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(_directory);
        File.WriteAllText(store.FilePath, "{ not json");

        Assert.Null(store.Load().LibraryFolder);
    }
}

public class AppSettingsTests
{
    [Fact]
    public void Using_a_library_makes_it_current_and_most_recent()
    {
        var settings = new AppSettings();
        settings.UseLibrary("/Volumes/NAS/Movies");
        settings.UseLibrary("/Volumes/NAS/TV Shows");
        settings.UseLibrary("/Volumes/NAS/Movies");

        Assert.Equal("/Volumes/NAS/Movies", settings.LibraryFolder);
        Assert.Equal(["/Volumes/NAS/Movies", "/Volumes/NAS/TV Shows"], settings.RecentLibraryFolders);
        Assert.Equal(["/Volumes/NAS/TV Shows"], settings.OtherLibraries);
    }

    [Fact]
    public void The_same_folder_with_a_trailing_slash_is_not_listed_twice()
    {
        var settings = new AppSettings();
        settings.UseLibrary("/Volumes/NAS/Movies/");
        settings.UseLibrary("/Volumes/NAS/Movies");

        Assert.Single(settings.RecentLibraryFolders);
    }

    [Fact]
    public void Only_the_most_recent_folders_are_remembered()
    {
        var settings = new AppSettings();
        for (var i = 1; i <= AppSettings.MaxRecentLibraries + 2; i++)
            settings.UseLibrary($"/Volumes/NAS/Library {i}");

        Assert.Equal(AppSettings.MaxRecentLibraries, settings.RecentLibraryFolders.Count);
        Assert.Equal("/Volumes/NAS/Library 7", settings.RecentLibraryFolders[0]);
        Assert.DoesNotContain("/Volumes/NAS/Library 1", settings.RecentLibraryFolders);
    }
}
