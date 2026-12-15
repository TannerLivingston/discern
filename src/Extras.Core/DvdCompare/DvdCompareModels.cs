using Extras.Core.Matching;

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
public sealed record DvdRelease(string Name, IReadOnlyList<ListedExtra> Extras, IReadOnlyList<FilmVersion> FilmVersions)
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

/// <summary>A dvdcompare.net request failed, with a message fit to show the user.</summary>
public sealed class DvdCompareException(string message, Exception? inner = null) : Exception(message, inner);
