using System.Globalization;
using System.Text.RegularExpressions;

namespace Extras.Core.MakeMkv;

/// <summary>Turns a disc's volume label into something to search dvdcompare for.</summary>
public static partial class DiscLabel
{
    // Words studios add to labels that aren't part of the title.
    [GeneratedRegex(@"\b(?:DISC|DISK|D)\s*\d+\b|\b(?:BLU\s?RAY|BD|BD25|BD50|BD66|UHD|4K|DVD|DVD9|DVD5|WS|FS|16X9|NTSC|PAL|R[1-6]|US|UK|CE|SE)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NoiseWords();

    /// <summary>"THE_NORTHMAN_DISC1" becomes "The Northman". Returns null when nothing useful is left.</summary>
    public static string? ToSearchText(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return null;

        var text = label.Replace('_', ' ').Replace('.', ' ');
        text = NoiseWords().Replace(text, " ");
        text = Regex.Replace(text, @"\s+", " ").Trim(' ', '-');
        if (text.Length < 2 || !text.Any(char.IsLetter))
            return null;

        // Labels are usually all capitals; make them readable.
        if (text == text.ToUpperInvariant())
            text = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant());
        return text;
    }
}
