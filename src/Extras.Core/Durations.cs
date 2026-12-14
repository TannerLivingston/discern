using System.Globalization;

namespace Extras.Core;

/// <summary>
/// Parses and formats the running times used by dvdcompare.net ("12:28", "1:02:03")
/// and by makemkvcon ("0:12:28").
/// </summary>
public static class Durations
{
    /// <summary>
    /// Parses "m:ss", "mm:ss", "mmm:ss" or "h:mm:ss". Seconds (and minutes, in the
    /// three-part form) must be below 60.
    /// </summary>
    public static bool TryParse(string? text, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Trim().Split(':');
        if (parts.Length is < 2 or > 3)
            return false;

        var numbers = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return false;
        }

        if (numbers[^1] >= 60 || (parts.Length == 3 && numbers[1] >= 60))
            return false;

        duration = parts.Length == 2
            ? new TimeSpan(0, numbers[0], numbers[1])
            : new TimeSpan(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    /// <summary>Formats as "m:ss" under an hour, otherwise "h:mm:ss".</summary>
    public static string Format(TimeSpan duration) =>
        duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{(int)duration.TotalMinutes}:{duration.Seconds:00}";
}
