using System.Text.RegularExpressions;
using Extras.Core.DvdCompare;

namespace Extras.Core.Output;

/// <summary>
/// Turns dvdcompare titles into file and folder names that are valid on Windows, macOS and Linux.
/// Ported from DVDExtrasRenamer's CleanupExtrasTitle.
/// </summary>
public static partial class FileNamer
{
    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    // Any parenthetical except a bare year such as "(1982)": "(17 pages)", "(with Play All)", "(2160p)".
    [GeneratedRegex(@"\((?!\d{4}\))[^)]*\)")]
    private static partial Regex NonYearParenthetical();

    [GeneratedRegex("[\"“”„«»]")]
    private static partial Regex DoubleQuotes();

    // Single quotes used as quotation marks, not apostrophes inside a word ("Aurvandil's" keeps its apostrophe).
    [GeneratedRegex(@"(?<!\p{L})['‘’]|['‘’](?!\p{L})")]
    private static partial Regex QuotingSingleQuotes();

    [GeneratedRegex(@"(?<=^|\s)featurette(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex FeaturetteLabel();

    [GeneratedRegex(@"\s*:\s*")]
    private static partial Regex Colon();

    [GeneratedRegex(@"[<>""/\\|?*\x00-\x1F]")]
    private static partial Regex InvalidCharacters();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>
    /// Cleans an extra's title for display and as a file name: drops non-year parentheticals,
    /// quotation marks, the word "featurette" and unreadable "�" characters, turns colons into
    /// " - ", and removes characters no file system allows.
    /// </summary>
    public static string CleanTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return "";

        var text = title.Replace("�", "");
        text = NonYearParenthetical().Replace(text, " ");
        text = DoubleQuotes().Replace(text, "");
        text = QuotingSingleQuotes().Replace(text, "");
        text = text.Replace('’', '\'').Replace('‘', '\'');
        text = FeaturetteLabel().Replace(text, "");
        return ToSafeName(text);
    }

    /// <summary>"The Northman (2022)": the movie folder name Jellyfin, Emby, Plex and Kodi expect.</summary>
    public static string MovieFolderName(FilmTitle film) => ToSafeName(film.DisplayName);

    /// <summary>
    /// Makes any text safe as a single file or folder name, without changing its wording:
    /// colons become " - ", forbidden characters go, and trailing dots and spaces are trimmed (Windows rejects
    /// them at the end of a name). A final dot goes from extras' names too ("Marketing E.T.mkv", not
    /// "Marketing E.T..mkv"), which looks cleaner in a folder.
    /// </summary>
    public static string ToSafeName(string text)
    {
        var name = Colon().Replace(text ?? "", " - ");
        name = InvalidCharacters().Replace(name, "");
        name = Whitespace().Replace(name, " ").Trim().TrimEnd('.', ' ').Trim('-', ' ');

        if (WindowsReservedNames.Contains(name))
            name += "_";

        return name;
    }
}
