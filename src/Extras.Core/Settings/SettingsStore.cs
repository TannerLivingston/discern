using System.Text.Json;
using System.Text.Json.Serialization;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Settings;

public sealed partial class AppSettings
{
    /// <summary>How many library folders to remember.</summary>
    public const int MaxRecentLibraries = 5;

    /// <summary>Where makemkvcon is, if not where MakeMKV normally installs it.</summary>
    public string? MakeMkvPath { get; set; }

    /// <summary>The library folder in use, e.g. "/Volumes/media/Movies". Each film gets a folder inside it.</summary>
    public string? LibraryFolder { get; set; }

    /// <summary>
    /// Library folders used before, most recent first, including the current one. Lets you switch
    /// between e.g. Movies and TV Shows with one pick.
    /// </summary>
    public List<string> RecentLibraryFolders { get; set; } = [];

    /// <summary>
    /// The media server the library is for ("Jellyfin", "Emby", "Plex" or "Kodi"), which decides how
    /// files are named and arranged. Null until chosen: Discern asks at the start. A value it
    /// doesn't know counts as not chosen, rather than spoiling the rest of the settings.
    /// </summary>
    [JsonConverter(typeof(OptionalEnumConverter<MediaServer>))]
    public MediaServer? MediaServer { get; set; }

    /// <summary>The profile for <see cref="MediaServer"/>; Jellyfin's until one is chosen.</summary>
    [JsonIgnore]
    public MediaServerProfile MediaServerProfile => MediaServer is { } server ? MediaServerProfile.For(server) : MediaServerProfile.Jellyfin;

    /// <summary>
    /// Languages whose audio and subtitles are kept, by ISO 639-2 code ("eng"). Tracks in other
    /// languages are left out. Null or empty keeps every language.
    /// </summary>
    public List<string>? PreferredLanguages { get; set; }

    /// <summary>
    /// Whether Discern asks GitHub once a day if there's a newer release, to say so at the start.
    /// Set it to false in settings.json to turn the check off; <c>discern --update</c> still works.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>The longest <see cref="MinLengthSeconds"/> allowed: ten minutes.</summary>
    public const int MaxMinLengthSeconds = 600;

    /// <summary>
    /// Titles shorter than this many seconds are left out of the scan (MakeMKV's <c>--minlength</c>),
    /// and every rip uses the same value, so titles keep their numbers. From 0 to 600; values
    /// outside that are clamped. Default 10: short enough to keep start-up trailers, long enough to
    /// drop most menu and logo clips.
    /// </summary>
    public int MinLengthSeconds
    {
        get => _minLengthSeconds;
        set => _minLengthSeconds = Math.Clamp(value, 0, MaxMinLengthSeconds);
    }

    private int _minLengthSeconds = MakeMkvClient.DefaultMinLengthSeconds;

    /// <summary>The narrowest and widest <see cref="MatchToleranceSeconds"/> allowed.</summary>
    public const double MinMatchToleranceSeconds = 1, MaxMatchToleranceSeconds = 10;

    /// <summary>
    /// How many seconds a title's length may differ from a listed running time and still match it.
    /// From 1 to 10; values outside that are clamped. Default 2, since dvdcompare lists whole seconds
    /// and MakeMKV rounds. Wider finds extras whose listed times are a little off, but makes wrong
    /// matches more likely.
    /// </summary>
    public double MatchToleranceSeconds
    {
        get => _matchToleranceSeconds;
        set => _matchToleranceSeconds = double.IsNaN(value)
            ? TitleMatcher.DefaultTolerance.TotalSeconds
            : Math.Clamp(value, MinMatchToleranceSeconds, MaxMatchToleranceSeconds);
    }

    private double _matchToleranceSeconds = TitleMatcher.DefaultTolerance.TotalSeconds;

    /// <summary><see cref="MatchToleranceSeconds"/> as a length.</summary>
    [JsonIgnore]
    public TimeSpan MatchTolerance => TimeSpan.FromSeconds(MatchToleranceSeconds);

    /// <summary>
    /// Whether Discern suggests, after ripping a disc TheDiscDB doesn't know, adding it there.
    /// "Don't ask again" sets it to false; set it back to true in settings.json to be asked again.
    /// </summary>
    public bool OfferTheDiscDbContributions { get; set; } = true;

    [JsonIgnore]
    public TrackLanguages TrackLanguages => TrackLanguages.Preferred(PreferredLanguages);

    /// <summary>The remembered library folders other than the current one, most recent first.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> OtherLibraries =>
        RecentLibraryFolders.Where(folder => LibraryFolder is null || !SamePath(folder, LibraryFolder)).ToList();

    /// <summary>Makes <paramref name="folder"/> the current library and the most recent one.</summary>
    public void UseLibrary(string folder)
    {
        LibraryFolder = folder;
        RecentLibraryFolders.RemoveAll(existing => SamePath(existing, folder));
        RecentLibraryFolders.Insert(0, folder);
        if (RecentLibraryFolders.Count > MaxRecentLibraries)
            RecentLibraryFolders.RemoveRange(MaxRecentLibraries, RecentLibraryFolders.Count - MaxRecentLibraries);
    }

    /// <summary>Settings saved before recent folders existed only have <see cref="LibraryFolder"/>.</summary>
    internal void Upgrade()
    {
        if (LibraryFolder is not null && !RecentLibraryFolders.Any(folder => SamePath(folder, LibraryFolder)))
            RecentLibraryFolders.Insert(0, LibraryFolder);
    }

    // macOS and Windows file systems ignore case by default; Linux doesn't.
    private static bool SamePath(string a, string b) => string.Equals(
        a.TrimEnd('/', '\\'),
        b.TrimEnd('/', '\\'),
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Reads and writes an optional enum by name ("Plex"). Anything else (a misspelt name, a number)
/// reads as null, so one bad value in settings.json doesn't reset every other setting.
/// </summary>
internal sealed class OptionalEnumConverter<T> : JsonConverter<T?> where T : struct, Enum
{
    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.Skip();
            return null;
        }

        // By name only: Enum.TryParse would also take "2" or "Emby, Plex".
        var text = reader.GetString();
        foreach (var value in Enum.GetValues<T>())
        {
            if (string.Equals(value.ToString(), text, StringComparison.OrdinalIgnoreCase))
                return value;
        }

        return null;
    }

    public override void Write(Utf8JsonWriter writer, T? value, JsonSerializerOptions options)
    {
        if (value is { } known)
            writer.WriteStringValue(known.ToString());
        else
            writer.WriteNullValue();
    }
}

/// <summary>Loads and saves <see cref="AppSettings"/> as settings.json in the given folder.</summary>
public sealed class SettingsStore(string directory)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string FilePath { get; } = Path.Combine(directory, "settings.json");

    /// <summary>Returns defaults when the file is missing or unreadable.</summary>
    public AppSettings Load()
    {
        AppSettings settings;
        try
        {
            settings = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings()
                : new AppSettings();
        }
        catch (JsonException)
        {
            settings = new AppSettings();
        }

        settings.Upgrade();
        return settings;
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(directory);

        // Write a temporary file and swap it in, so a crash never leaves half a settings file.
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temporary, FilePath, overwrite: true);
    }
}
