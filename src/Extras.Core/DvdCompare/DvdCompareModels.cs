namespace Extras.Core.DvdCompare;

/// <summary>One film/format entry from a dvdcompare.net search.</summary>
/// <param name="RawTitle">The title as dvdcompare lists it, e.g. "Northman (The) (Blu-ray 4K) (2022)".</param>
/// <param name="Href">Relative link to the comparison page, e.g. "film.php?fid=61330".</param>
/// <param name="Winner">dvdcompare's verdict, e.g. "Draw".</param>
/// <param name="Comparison">The editions being compared, e.g. "Blu-ray ALL(America) vs Blu-ray ALL(Canada)".</param>
public sealed record DvdCompareSearchResult(string RawTitle, string Href, string? Winner, string? Comparison)
{
    /// <summary>The title split into name, year and format.</summary>
    public FilmTitle Film { get; } = FilmTitle.Parse(RawTitle);
}

/// <summary>One edition on a comparison page (region, distributor, year), its extras and its cuts of the film.</summary>
public sealed record DvdRelease(string Name, IReadOnlyList<DvdExtra> Extras, IReadOnlyList<FilmVersion> FilmVersions)
{
    /// <summary>
    /// Different cuts of the film that sit together on one disc ("Theatrical Cut" and "Extended Cut"),
    /// which become Jellyfin versions. Usually empty: one copy of the film per disc, including
    /// 4K + Blu-ray combo packs where each disc carries the same film ("* The Film (2160p)" and
    /// "* The Film (1080p)"). You rip one disc at a time, so those are never two versions at once.
    /// </summary>
    public IReadOnlyList<FilmVersion> CutsOnOneDisc { get; } = FilmVersions
        .GroupBy(v => v.Disc)
        .Select(disc => disc.DistinctBy(v => v.Label, StringComparer.OrdinalIgnoreCase).ToList())
        .Where(cuts => cuts.Count >= 2)
        .MaxBy(cuts => cuts.Count) ?? [];
}

/// <summary>
/// The film itself, as dvdcompare lists it on a "*" line: "* The Film", or a named cut with its
/// running time such as "* Extended Cut (2:28:10)".
/// </summary>
public sealed record FilmVersion(string Label, TimeSpan? Duration, string? Disc)
{
    private static readonly HashSet<string> GenericLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "The Film", "Film", "The Feature", "Feature", "Main Feature", "The Movie", "Movie",
    };

    /// <summary>"The Film" and the like say nothing about which cut it is.</summary>
    public bool IsGeneric => GenericLabels.Contains(Label);
}

/// <summary>A timed extra listed on dvdcompare.net.</summary>
/// <param name="Title">Cleaned up for display and for use as a file name.</param>
/// <param name="RawTitle">As dvdcompare lists it (entities decoded, leading dashes removed).</param>
/// <param name="Duration">Running time as listed.</param>
/// <param name="Depth">Nesting level: 0 for no leading dash, 1 for "- ", 2 for "-- ", and so on.</param>
/// <param name="Disc">The disc heading it appears under, e.g. "DISC ONE (Blu-ray)".</param>
/// <param name="Section">The nearest untimed heading above it, e.g. "Extras (with Play All)" or "Start-up Trailers".</param>
/// <param name="ParentTitle">For nested items (such as individual deleted scenes), the extra they belong to.</param>
public sealed record DvdExtra(
    string Title,
    string RawTitle,
    TimeSpan Duration,
    int Depth,
    string? Disc,
    string? Section,
    string? ParentTitle)
{
    /// <summary>
    /// dvdcompare serves some accented letters and curly apostrophes as U+FFFD (the "�" replacement
    /// character), so the original letter is lost. Such names need a human to check them.
    /// </summary>
    public bool HasUnreadableCharacters => RawTitle.Contains('�');

    /// <summary>Trailers for other films that play when the disc starts. Rarely worth ripping.</summary>
    public bool IsStartupTrailer =>
        Section is not null && Section.Contains("start-up", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A dvdcompare.net request failed, with a message fit to show the user.</summary>
public sealed class DvdCompareException(string message, Exception? inner = null) : Exception(message, inner);
