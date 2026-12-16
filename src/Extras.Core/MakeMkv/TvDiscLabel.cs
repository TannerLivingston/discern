using System.Globalization;
using System.Text.RegularExpressions;

namespace Extras.Core.MakeMkv;

/// <summary>
/// Reads a TV disc's volume label: "EXAMPLE_SHOW_S2_D1" is season 2 of "Example Show", to search
/// for and to suggest as the season.
/// </summary>
public static partial class TvDiscLabel
{
    // "S2", "S02", "SEASON 2", "SERIES_2", "SSN2", also run into a disc number ("S2D1").
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:SEASON|SERIES|SSN|S)\s*(\d{1,2})(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonMarker();

    /// <summary>The show's name to search for, and the season the label names, if it does.</summary>
    public static (string? Show, int? Season) Read(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return (null, null);

        var text = label.Replace('_', ' ').Replace('.', ' ');
        int? season = null;
        var match = SeasonMarker().Match(text);
        if (match.Success)
        {
            season = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            text = text.Remove(match.Index, match.Length).Insert(match.Index, " ");
        }

        return (DiscLabel.ToSearchText(text), season);
    }
}
