using System.Globalization;
using System.Text.RegularExpressions;

namespace Extras.Core.DvdCompare;

/// <summary>
/// A dvdcompare.net title such as "Northman (The) (Blu-ray 4K) (2022)", split into
/// a readable name ("The Northman"), the year and the disc format.
/// </summary>
public sealed partial record FilmTitle(string Name, int? Year, string? Format)
{
    [GeneratedRegex(@"\s*\((\d{4})\)\s*$")]
    private static partial Regex TrailingYear();

    [GeneratedRegex(@"\s*\(([^()]*)\)\s*$")]
    private static partial Regex TrailingParenthetical();

    [GeneratedRegex(@"^(?:Blu-ray|DVD|HD DVD|UHD|4K|3D|UMD|VHS|Laserdisc|VCD)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FormatTag();

    [GeneratedRegex(@"^(?<rest>.+?)\s*\((?<article>The|A|An)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingArticle();

    [GeneratedRegex(@"^(?:the|an|a)\s+(?=\S)", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingArticle();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>"The Northman (2022)", or just the name when the year is unknown.</summary>
    public string DisplayName => Year is null ? Name : $"{Name} ({Year})";

    /// <summary>
    /// The disc format. dvdcompare only tags Blu-ray, 4K, HD DVD and so on; an untagged entry,
    /// such as plain "Apollo 13 (1995)", is the DVD.
    /// </summary>
    public string DiscFormat => Format ?? "DVD";

    public static FilmTitle Parse(string raw)
    {
        var text = Whitespace().Replace(raw ?? "", " ").Trim();

        int? year = null;
        var match = TrailingYear().Match(text);
        if (match.Success)
        {
            year = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            text = text[..match.Index];
        }

        // Formats come last before the year and can stack, e.g. "(Blu-ray 4K)" or "(DVD) (3D)".
        string? format = null;
        while ((match = TrailingParenthetical().Match(text)).Success && FormatTag().IsMatch(match.Groups[1].Value))
        {
            format = format is null ? match.Groups[1].Value : $"{match.Groups[1].Value} {format}";
            text = text[..match.Index];
        }

        // dvdcompare files "The Northman" as "Northman (The)".
        var article = TrailingArticle().Match(text);
        if (article.Success)
            text = $"{article.Groups["article"].Value} {article.Groups["rest"].Value}";

        return new FilmTitle(text.Trim(), year, format);
    }

    /// <summary>
    /// Turns what the user typed into a dvdcompare search term. dvdcompare matches substrings
    /// and stores "The Northman" as "Northman (The)", so a leading article would find nothing:
    /// "The Northman" becomes "Northman".
    /// </summary>
    public static string ToSearchQuery(string title)
    {
        var text = Whitespace().Replace(title ?? "", " ").Trim();
        return LeadingArticle().Replace(text, "");
    }
}
