using Extras.Core.Matching;
using System.Text.RegularExpressions;
using Extras.Core.Output;
using HtmlAgilityPack;

namespace Extras.Core.DvdCompare;

/// <summary>
/// Reads dvdcompare.net search results and comparison pages.
/// Ported from DVDExtrasRenamer's DvdDotComParser, with its three copies of the extras
/// parser merged into one that also keeps nesting, disc and section headings.
/// </summary>
public static partial class DvdCompareParser
{
    [GeneratedRegex(@"\((\d{1,3}:\d{2}(?::\d{2})?)\)")]
    private static partial Regex DurationInLine();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"<b\b", RegexOptions.IgnoreCase)]
    private static partial Regex BoldTag();

    [GeneratedRegex(@"\b(?:Blu-ray|DVD|UHD|4K|HD DVD)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseHeading();

    [GeneratedRegex(@"[\s ]+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^Winner:\s*", RegexOptions.IgnoreCase)]
    private static partial Regex WinnerPrefix();

    /// <summary>Parses the results list of adv_search_results.php.</summary>
    public static IReadOnlyList<DvdCompareSearchResult> ParseSearchResults(string html)
    {
        var doc = Load(html);
        var items = doc.DocumentNode.SelectNodes("//li[.//a[contains(@href,'film.php?fid=')]]");
        if (items is null)
            return [];

        var results = new List<DvdCompareSearchResult>();
        foreach (var li in items)
        {
            var link = li.SelectSingleNode(".//a[contains(@href,'film.php?fid=')]");
            if (link is null)
                continue;

            var title = Clean(link.InnerText);
            var href = HtmlEntity.DeEntitize(link.GetAttributeValue("href", "")).Trim();
            if (title.Length == 0 || href.Length == 0)
                continue;

            var winnerNode = li.SelectSingleNode(".//i");
            var winner = winnerNode is null ? null : WinnerPrefix().Replace(Clean(winnerNode.InnerText), "");

            // After the "|" comes the list of editions being compared.
            var text = Clean(li.InnerText);
            var bar = text.IndexOf('|');
            var comparison = bar >= 0 ? text[(bar + 1)..].Trim() : null;

            results.Add(new DvdCompareSearchResult(title, href, NullIfEmpty(winner), NullIfEmpty(comparison)));
        }

        return results;
    }

    /// <summary>
    /// Parses a comparison page (film.php) into its editions and their timed extras.
    /// Editions without any timed extras are left out.
    /// </summary>
    public static IReadOnlyList<DvdRelease> ParseReleases(string html)
    {
        var doc = Load(html);
        var releases = new List<DvdRelease>();

        // Each edition sits in a <td width="80%"> that starts with an <h3> naming it.
        foreach (var cell in doc.DocumentNode.SelectNodes("//td[@width='80%']") ?? Enumerable.Empty<HtmlNode>())
        {
            var heading = cell.SelectSingleNode(".//h3");
            if (heading is null)
                continue;

            var name = string.Join(" · ", HtmlLines(heading.InnerHtml));
            if (!ReleaseHeading().IsMatch(name))
                continue; // e.g. "CUTS:" or "UPDATE LOG:"

            var release = ParseRelease(name, ExtrasBlocks(cell));
            if (release is not null)
                releases.Add(release);
        }

        if (releases.Count > 0)
            return releases;

        // Unfamiliar layout: fall back to every extras block on the page as one release.
        var everything = ParseRelease("All editions on this page", ExtrasBlocks(doc.DocumentNode));
        return everything is null ? [] : [everything];
    }

    private static DvdRelease? ParseRelease(string name, IEnumerable<HtmlNode> extrasBlocks)
    {
        var extras = new List<ListedExtra>();
        var versions = new List<FilmVersion>();
        foreach (var block in extrasBlocks)
        {
            var parsed = ParseExtrasBlock(block.InnerHtml);
            extras.AddRange(parsed.Extras);
            versions.AddRange(parsed.FilmVersions);
        }

        // An edition is only useful if it lists something timed.
        return extras.Count > 0 || versions.Any(v => v.Duration is not null)
            ? new DvdRelease(name, extras, versions)
            : null;
    }

    /// <summary>
    /// Parses the inner HTML of one "Extras:" description: lines separated by &lt;br&gt;,
    /// bold disc headings, "*" lines for the film itself ("* The Film", "* Extended Cut (2:28:10)"),
    /// untimed section headings, and timed items with leading dashes for nesting.
    /// </summary>
    internal static (IReadOnlyList<ListedExtra> Extras, IReadOnlyList<FilmVersion> FilmVersions) ParseExtrasBlock(string innerHtml)
    {
        var extras = new List<ListedExtra>();
        var versions = new List<FilmVersion>();
        var openParents = new List<ListedExtra>();
        string? disc = null;
        string? section = null;

        foreach (var htmlLine in LineBreak().Split(innerHtml))
        {
            var text = Clean(HtmlEntity.DeEntitize(Tag().Replace(htmlLine, " ")));
            if (text.Length == 0)
                continue;

            var depth = text.TakeWhile(c => c == '-').Count();
            var body = text[depth..].Trim();
            var duration = DurationInLine().Match(body);

            if (depth == 0 && body.StartsWith('*'))
            {
                var entry = body.TrimStart('*').Trim();
                var runtime = DurationInLine().Match(entry);
                TimeSpan? filmLength = runtime.Success && Durations.TryParse(runtime.Groups[1].Value, out var parsed) ? parsed : null;
                var label = FileNamer.CleanTitle(runtime.Success ? entry[..runtime.Index] : entry);
                if (label.Length > 0)
                    versions.Add(new FilmVersion(label, filmLength, disc));
                openParents.Clear();
                continue;
            }

            if (!duration.Success)
            {
                if (depth == 0 && BoldTag().IsMatch(htmlLine))
                {
                    disc = body;
                    section = null;
                    openParents.Clear();
                }
                else if (depth == 0)
                {
                    section = body;
                    openParents.Clear();
                }

                continue;
            }

            if (!Durations.TryParse(duration.Groups[1].Value, out var length))
                continue;

            var rawTitle = body[..duration.Index].Trim();
            var title = FileNamer.CleanTitle(rawTitle);
            if (title.Length == 0)
                continue;

            while (openParents.Count > 0 && openParents[^1].Depth >= depth)
                openParents.RemoveAt(openParents.Count - 1);

            var extra = new ListedExtra(title, rawTitle, length, depth, disc, section, openParents.LastOrDefault()?.Title);
            openParents.Add(extra);

            var isDuplicate = extras.Any(e => e.Disc == disc && e.RawTitle == rawTitle && e.Duration == length);
            if (!isDuplicate)
                extras.Add(extra);
        }

        return (extras, versions);
    }

    private static IEnumerable<HtmlNode> ExtrasBlocks(HtmlNode root) =>
        root.SelectNodes(".//li[div[@class='label' and normalize-space()='Extras:']]/div[@class='description']")
        ?? Enumerable.Empty<HtmlNode>();

    private static IEnumerable<string> HtmlLines(string innerHtml) =>
        LineBreak().Split(innerHtml)
            .Select(line => Clean(HtmlEntity.DeEntitize(Tag().Replace(line, " "))))
            .Where(line => line.Length > 0);

    private static HtmlDocument Load(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        return doc;
    }

    private static string Clean(string text) => Whitespace().Replace(text, " ").Trim();

    private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
