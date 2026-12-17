using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Extras.Core.Settings;

/// <summary>What a library folder holds, which decides how a disc is named and laid out.</summary>
public enum LibraryKind
{
    /// <summary>Films: "Title (Year)/Title (Year).mkv", with the extras beside it.</summary>
    Films,

    /// <summary>TV shows: "Show (Year)/Season 01/Show (Year) S01E01.mkv".</summary>
    TvShows,
}

/// <summary>
/// Which library folders hold films and which hold TV shows. Remembered per folder, since the app
/// already switches between folders (e.g. Movies and TV Shows). The media server stays one
/// setting for the whole app.
/// </summary>
public sealed partial class AppSettings
{
    [GeneratedRegex(@"\b(?:tv|television|shows?|series)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TvFolderName();

    /// <summary>
    /// What each library folder holds, by folder: "Films" or "TvShows". A folder that isn't listed
    /// hasn't been asked about yet. A value the app doesn't know counts as not asked.
    /// </summary>
    public Dictionary<string, string> LibraryKinds { get; set; } = [];

    /// <summary>What <paramref name="folder"/> holds, or null if the user hasn't said.</summary>
    public LibraryKind? KindOf(string folder)
    {
        foreach (var (path, kind) in LibraryKinds)
        {
            if (SamePath(path, folder) && Enum.TryParse<LibraryKind>(kind, ignoreCase: true, out var known) && Enum.IsDefined(known))
                return known;
        }

        return null;
    }

    /// <summary>Remembers what <paramref name="folder"/> holds.</summary>
    public void SetKind(string folder, LibraryKind kind)
    {
        foreach (var path in LibraryKinds.Keys.Where(path => SamePath(path, folder)).ToList())
            LibraryKinds.Remove(path);
        LibraryKinds[folder] = kind.ToString();
    }

    /// <summary>A guess from the folder's name: "TV Shows", "Series" or "Television" hold TV shows; anything else films.</summary>
    public static LibraryKind GuessKind(string folder) =>
        TvFolderName().IsMatch(Path.GetFileName(folder.TrimEnd('/', '\\'))) ? LibraryKind.TvShows : LibraryKind.Films;

    /// <summary>What the folder holds: what the user said, or the guess from its name.</summary>
    [JsonIgnore]
    public LibraryKind CurrentKind => LibraryFolder is { } folder ? KindOf(folder) ?? GuessKind(folder) : LibraryKind.Films;
}
