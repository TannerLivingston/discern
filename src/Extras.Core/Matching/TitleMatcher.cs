using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;

namespace Extras.Core.Matching;

/// <summary>What a disc title appears to be.</summary>
public enum TitleRole
{
    /// <summary>The film itself.</summary>
    Film,

    /// <summary>Another cut of the film on the same disc, e.g. the extended cut.</summary>
    Version,

    /// <summary>A named extra (from dvdcompare or TheDiscDB).</summary>
    Extra,

    /// <summary>A title that plays several others in a row ("Play All").</summary>
    PlayAll,

    /// <summary>The same length as the film: usually the film again (another playlist or language).</summary>
    Duplicate,

    /// <summary>Not identified: nothing listed has this length, or TheDiscDB doesn't name it.</summary>
    Unknown,
}

/// <summary>Where a disc's names came from.</summary>
public enum NameSource
{
    /// <summary>Matched by running time to an edition on dvdcompare.net (or named by hand, with no listing).</summary>
    DvdCompare,

    /// <summary>This exact disc's entry on TheDiscDB, matched title by title.</summary>
    TheDiscDb,
}

/// <param name="Uncertain">Another listed extra or another title has nearly the same length, so the two could be swapped.</param>
public sealed record TitleMatch(DiscTitle Title, TitleRole Role, ListedExtra? Extra, FilmVersion? Cut, bool Uncertain, string? Note);

/// <param name="Disc">Which disc the names are for: the dvdcompare disc heading whose extras matched best, e.g. "DISC TWO (Blu-ray)", or TheDiscDB's release and disc, e.g. "2022 4K, 4K disc".</param>
/// <param name="Listed">That disc's listed extras (each once).</param>
/// <param name="NotFound">Listed extras with no title on this disc.</param>
/// <param name="Source">Where the names came from.</param>
public sealed record MatchResult(
    IReadOnlyList<TitleMatch> Titles,
    string? Disc,
    IReadOnlyList<ListedExtra> Listed,
    IReadOnlyList<ListedExtra> NotFound,
    NameSource Source = NameSource.DvdCompare)
{
    public int ExtrasFound => Listed.Count - NotFound.Count;
}

/// <summary>
/// Matches a disc's titles to an edition on dvdcompare by running time, one title per extra.
/// </summary>
public static class TitleMatcher
{
    /// <summary>dvdcompare lists whole seconds and MakeMKV rounds, so lengths can differ slightly.</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(2);

    /// <summary>Anything shorter isn't taken for the film.</summary>
    public static readonly TimeSpan FilmMinimum = TimeSpan.FromMinutes(40);

    /// <summary>A listed cut's running time can be a little off from the disc's.</summary>
    private static readonly TimeSpan CutTolerance = TimeSpan.FromMinutes(2);

    public static MatchResult Match(DiscInfo disc, DvdRelease release)
    {
        var titles = disc.Titles;

        // Editions with several discs list each disc's extras under its own heading. Use the
        // heading whose extras match this disc best; the rest are on other discs.
        var groups = release.Extras
            .GroupBy(e => e.Disc)
            .Select(g => (Disc: g.Key, Extras: g.DistinctBy(e => (e.RawTitle, e.Duration)).ToList()))
            .ToList();
        if (groups.Count == 0)
            groups.Add((null, []));

        var best = groups
            .Select(g => (g.Disc, g.Extras, Assigned: Assign(titles, g.Extras)))
            .OrderByDescending(g => g.Assigned.Count)
            .First();

        var byTitle = new Dictionary<int, TitleMatch>();
        foreach (var (title, extra) in best.Assigned)
        {
            var uncertain = best.Extras.Any(other => other != extra && Close(title.Duration, other.Duration, Tolerance))
                || titles.Any(other => other != title && Close(other.Duration, extra.Duration, Tolerance));
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Extra, extra, null, uncertain, null);
        }

        MarkPlayAllsAmongExtras(byTitle, best.Extras);

        var longest = titles.MaxBy(t => t.Duration);
        MarkPlayAllsBySegments(titles, byTitle, longest);

        var expectFilm = release.FilmVersions.Count == 0 || best.Disc is null || best.Assigned.Count == 0
            || release.FilmVersions.Any(v => v.Disc is null || v.Disc == best.Disc);
        if (expectFilm)
            MarkFilm(titles, byTitle, release.FilmVersions.Where(v => v.Disc is null || best.Disc is null || v.Disc == best.Disc).ToList());

        foreach (var title in titles.Where(t => !byTitle.ContainsKey(t.Index)))
        {
            var note = title.Duration >= FilmMinimum ? "A long title. Another cut of the film, or a long extra?" : null;
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Unknown, null, null, false, note);
        }

        var found = byTitle.Values.Where(m => m.Extra is not null).Select(m => m.Extra!).ToHashSet();
        return new MatchResult(
            titles.Select(t => byTitle[t.Index]).ToList(),
            best.Disc,
            best.Extras,
            best.Extras.Where(e => !found.Contains(e)).ToList());
    }

    /// <summary>
    /// One title per extra and one extra per title, closest lengths first. Ties keep the disc's
    /// order and dvdcompare's order, which usually agree.
    /// </summary>
    private static List<(DiscTitle Title, ListedExtra Extra)> Assign(IReadOnlyList<DiscTitle> titles, IReadOnlyList<ListedExtra> extras)
    {
        var candidates =
            from t in titles.Select((title, order) => (title, order))
            from e in extras.Select((extra, order) => (extra, order))
            let difference = (t.title.Duration - e.extra.Duration).Duration()
            where difference <= Tolerance
            orderby difference, e.order, t.order
            select (t.title, e.extra);

        var usedTitles = new HashSet<int>();
        var usedExtras = new HashSet<ListedExtra>();
        var assigned = new List<(DiscTitle, ListedExtra)>();
        foreach (var (title, extra) in candidates)
        {
            if (usedTitles.Contains(title.Index) || usedExtras.Contains(extra))
                continue;
            usedTitles.Add(title.Index);
            usedExtras.Add(extra);
            assigned.Add((title, extra));
        }

        return assigned;
    }

    /// <summary>
    /// A listed extra with nested items (e.g. "Deleted Scenes" over each scene) is usually a
    /// play-all of them. When the scenes were found as titles too, the play-all is a duplicate.
    /// </summary>
    private static void MarkPlayAllsAmongExtras(Dictionary<int, TitleMatch> byTitle, IReadOnlyList<ListedExtra> extras)
    {
        foreach (var match in byTitle.Values.ToList())
        {
            var parent = match.Extra!;
            var children = extras.Where(e => e.ParentTitle == parent.Title && e.Depth > parent.Depth).ToHashSet();
            var found = byTitle.Values.Count(m => m.Extra is not null && children.Contains(m.Extra));
            if (found > 0)
                byTitle[match.Title.Index] = match with
                {
                    Role = TitleRole.PlayAll,
                    Note = $"Plays the {children.Count} items listed under it, which were also found on their own.",
                };
        }
    }

    /// <summary>
    /// A title made of other titles' segments plays them in a row. Only for titles nothing else
    /// claimed, and never the longest title (the film is often made of several segments).
    /// </summary>
    internal static void MarkPlayAllsBySegments(IReadOnlyList<DiscTitle> titles, Dictionary<int, TitleMatch> byTitle, DiscTitle? longest)
    {
        var segments = titles.ToDictionary(t => t.Index, t => t.SegmentNumbers);
        foreach (var title in titles.Where(t => !byTitle.ContainsKey(t.Index) && t != longest && segments[t.Index].Count >= 2))
        {
            var parts = titles.Count(other => other != title
                && segments[other.Index].Count > 0
                && segments[other.Index].Count < segments[title.Index].Count
                && segments[other.Index].IsSubsetOf(segments[title.Index]));
            if (parts >= 2)
                byTitle[title.Index] = new TitleMatch(title, TitleRole.PlayAll, null, null, false, $"Plays {parts} other titles in a row.");
        }
    }

    private static void MarkFilm(IReadOnlyList<DiscTitle> titles, Dictionary<int, TitleMatch> byTitle, IReadOnlyList<FilmVersion> cuts)
    {
        var candidates = titles.Where(t => !byTitle.ContainsKey(t.Index) && t.Duration >= FilmMinimum).ToList();
        if (candidates.Count == 0)
            return;

        // Cuts with listed running times: match each to the closest long title.
        var timedCuts = cuts.Where(c => c.Duration is not null).DistinctBy(c => c.Label, StringComparer.OrdinalIgnoreCase).ToList();
        var matchedCuts = new List<(DiscTitle Title, FilmVersion Cut)>();
        foreach (var cut in timedCuts)
        {
            var title = candidates
                .Where(t => matchedCuts.All(m => m.Title != t) && Close(t.Duration, cut.Duration!.Value, CutTolerance))
                .MinBy(t => (t.Duration - cut.Duration!.Value).Duration());
            if (title is not null)
                matchedCuts.Add((title, cut));
        }

        DiscTitle film;
        if (matchedCuts.Count > 0)
        {
            var main = matchedCuts.FirstOrDefault(m => m.Cut.IsGeneric);
            if (main.Title is null)
                main = matchedCuts[0];
            film = main.Title;
            byTitle[film.Index] = new TitleMatch(film, TitleRole.Film, null, main.Cut, false, null);
            foreach (var (title, cut) in matchedCuts.Where(m => m.Title != film))
                byTitle[title.Index] = new TitleMatch(title, TitleRole.Version, null, cut, false, null);
        }
        else
        {
            film = candidates.MaxBy(t => t.Duration)!;
            var lookalikes = candidates.Count(t => t != film && SameLength(t, film));
            var note = lookalikes > 0 ? "Several titles have the film's length. This is MakeMKV's first; check it if the film looks wrong." : null;
            // Several same-length titles: prefer the first, as MakeMKV lists the real one first more often.
            film = candidates.Where(t => SameLength(t, film)).MinBy(t => t.Index)!;
            byTitle[film.Index] = new TitleMatch(film, TitleRole.Film, null, null, lookalikes > 0, note);
        }

        foreach (var title in candidates.Where(t => !byTitle.ContainsKey(t.Index) && SameLength(t, film)))
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Duplicate, null, null, false, "Same length as the film: usually the film again.");
    }

    private static bool SameLength(DiscTitle a, DiscTitle b) => Close(a.Duration, b.Duration, TimeSpan.FromSeconds(60));

    private static bool Close(TimeSpan a, TimeSpan b, TimeSpan tolerance) => (a - b).Duration() <= tolerance;
}
