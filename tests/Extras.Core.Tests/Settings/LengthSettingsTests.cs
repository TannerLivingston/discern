using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Settings;

namespace Extras.Core.Tests.Settings;

/// <summary>The minimum title length and the matching tolerance, set in settings.json.</summary>
public sealed class LengthSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Defaults_are_MakeMKVs_minimum_and_two_seconds()
    {
        var settings = new AppSettings();

        Assert.Equal(MakeMkvClient.DefaultMinLengthSeconds, settings.MinLengthSeconds);
        Assert.Equal(10, settings.MinLengthSeconds);
        Assert.Equal(2, settings.MatchToleranceSeconds);
        Assert.Equal(TitleMatcher.DefaultTolerance, settings.MatchTolerance);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(30, 30)]
    [InlineData(600, 600)]
    [InlineData(100_000, 600)]
    public void The_minimum_length_is_kept_between_0_and_600_seconds(int value, int expected)
    {
        Assert.Equal(expected, new AppSettings { MinLengthSeconds = value }.MinLengthSeconds);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(2.5, 2.5)]
    [InlineData(10, 10)]
    [InlineData(60, 10)]
    [InlineData(double.NaN, 2)]
    public void The_tolerance_is_kept_between_1_and_10_seconds(double value, double expected)
    {
        Assert.Equal(expected, new AppSettings { MatchToleranceSeconds = value }.MatchToleranceSeconds);
    }

    [Fact]
    public void Both_are_saved_and_loaded_back()
    {
        var store = new SettingsStore(_directory);
        store.Save(new AppSettings { MinLengthSeconds = 30, MatchToleranceSeconds = 3.5 });

        var text = File.ReadAllText(store.FilePath);
        Assert.Contains("\"MinLengthSeconds\": 30", text);
        Assert.Contains("\"MatchToleranceSeconds\": 3.5", text);
        Assert.DoesNotContain("\"MatchTolerance\"", text);

        var loaded = new SettingsStore(_directory).Load();
        Assert.Equal(30, loaded.MinLengthSeconds);
        Assert.Equal(3.5, loaded.MatchToleranceSeconds);
        Assert.Equal(TimeSpan.FromSeconds(3.5), loaded.MatchTolerance);
    }

    [Fact]
    public void Silly_values_typed_into_the_file_are_clamped()
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(_directory);
        File.WriteAllText(store.FilePath, """{ "LibraryFolder": "/Volumes/media/Movies", "MinLengthSeconds": -1, "MatchToleranceSeconds": 500 }""");

        var loaded = store.Load();

        Assert.Equal("/Volumes/media/Movies", loaded.LibraryFolder);
        Assert.Equal(0, loaded.MinLengthSeconds);
        Assert.Equal(AppSettings.MaxMatchToleranceSeconds, loaded.MatchToleranceSeconds);
    }

    [Fact]
    public void Settings_saved_before_these_existed_get_the_defaults()
    {
        Directory.CreateDirectory(_directory);
        var store = new SettingsStore(_directory);
        File.WriteAllText(store.FilePath, """{ "LibraryFolder": "/Volumes/media/Movies", "CheckForUpdates": false }""");

        var loaded = store.Load();

        Assert.Equal(MakeMkvClient.DefaultMinLengthSeconds, loaded.MinLengthSeconds);
        Assert.Equal(2, loaded.MatchToleranceSeconds);
    }
}
