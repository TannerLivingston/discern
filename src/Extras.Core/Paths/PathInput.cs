using System.Text.RegularExpressions;

namespace Extras.Core.Paths;

/// <summary>
/// Cleans up a folder path that was typed, pasted, or dragged onto a terminal window.
/// </summary>
public static partial class PathInput
{
    [GeneratedRegex(@"\\(.)")]
    private static partial Regex ShellEscape();

    /// <summary>
    /// Handles what terminals paste when a folder is dragged in: surrounding quotes
    /// (Windows Terminal, iTerm), backslash-escaped spaces (macOS Terminal: "My\ Movies"),
    /// file:// URLs, a trailing space, and "~" for the home folder.
    /// </summary>
    /// <returns>The cleaned path, or null for blank input.</returns>
    public static string? Normalize(string? input, bool isWindows, string homeDirectory)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        var path = input.Trim();

        if (path.Length >= 2 && (path[0], path[^1]) is ('"', '"') or ('\'', '\''))
            path = path[1..^1];

        if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(path, UriKind.Absolute, out var uri))
        {
            path = uri.LocalPath;
        }
        else if (!isWindows)
        {
            // On Windows a backslash is the path separator, never an escape.
            path = ShellEscape().Replace(path, "$1");
        }

        if (path == "~")
            path = homeDirectory;
        else if (path.StartsWith("~/", StringComparison.Ordinal) || (isWindows && path.StartsWith(@"~\", StringComparison.Ordinal)))
            path = homeDirectory.TrimEnd('/', '\\') + (isWindows ? '\\' : '/') + path[2..];

        // Drop trailing separators, but keep a root such as "/" or "C:\".
        var trimmed = path.TrimEnd('/', '\\');
        if (trimmed.Length > 0 && !(isWindows && trimmed.EndsWith(':')))
            path = trimmed;

        return path.Length == 0 ? null : path;
    }
}
