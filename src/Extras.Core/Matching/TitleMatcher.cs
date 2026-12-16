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

    /// <summary>An episode of a TV show (see <see cref="TitleMatch.Episode"/>).</summary>
    Episode,
}

/// <summary>Where a disc's names came from.</summary>
public enum NameSource
{
    /// <summary>Matched by running time to an edition on dvdcompare.net (or named by hand, with no listing).</summary>
    DvdCompare,

    /// <summary>This exact disc's entry on TheDiscDB, matched title by title.</summary>
    TheDiscDb,

    /// <summary>A TV show's episodes, numbered in disc order, with episode names from TVmaze when it has them.</summary>
    TvMaze,
}

/// <param name="Uncertain">Another listed extra or another title has nearly the same length, so the two could be swapped.</param>
public sealed record TitleMatch(DiscTitle Title, TitleRole Role, ListedExtra? Extra, FilmVersion? Cut, bool Uncertain, string? Note)
{
    /// <summary>
    /// The listed items this one title plays in a row, when the disc doesn't have them as titles
    /// of their own: e.g. the scenes listed under "Deleted Scenes". Empty for most titles.
    /// </summary>
    public IReadOnlyList<ListedExtra> Holds { get; init; } = [];

    /// <summary>For an episode, which one it is; its name, when known, is <see cref="Extra"/>'s title.</summary>
    public Output.EpisodeNumber? Episode { get; init; }
}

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

    /// <summary>
    /// The disc is PAL, and the listed running times were shortened to PAL speed (by 23.976/25)
    /// because that found more: the listing gives film or NTSC times.
    /// </summary>
    public bool PalAdjusted { get; init; }
}

/// <summary>
/// Matches a disc's titles to an edition on dvdcompare by running time, one title per extra.
/// </summary>
public static class TitleMatcher
{
    /// <summary>
    /// dvdcompare lists whole seconds and MakeMKV rounds, so lengths can differ slightly.
    /// settings.json can change it ("MatchToleranceSeconds").
    /// </summary>
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromSeconds(2);

    /// <summary>Anything shorter isn't taken for the film.</summary>
    public static readonly TimeSpan FilmMinimum = TimeSpan.FromMinutes(40);

    /// <summary>A listed cut's running time can be a little off from the disc's.</summary>
    private static readonly TimeSpan CutTolerance = TimeSpan.FromMinutes(2);

    /// <summary>
    /// PAL discs play film at 25 frames a second instead of 23.976, so a film or NTSC running time
    /// lasts this fraction of it on a PAL disc: about 96%.
    /// </summary>
    public const double PalSpeed = 24000.0 / 1001.0 / 25.0;

    /// <summary>
    /// Shortened times are less exact (some PAL transfers are made from 24 fps masters, not
    /// 23.976, a 0.1% difference), so each may be off by this fraction of it, on top of the
    /// tolerance. About 1 second for a 10-minute extra.
    /// </summary>
    private const double PalSlack = 0.0015;

    /// <summary>
    /// Running times summed for a grouped title: each item after the first adds half the
    /// tolerance (each listed time is rounded), up to this many tolerances in all.
    /// </summary>
    private const double MaxGroupTolerances = 4;

    /// <param name="tolerance">How far a title's length may be from a listed time; <see cref="DefaultTolerance"/> if null.</param>
    public static MatchResult Match(DiscInfo disc, DvdRelease release, TimeSpan? tolerance = null)
    {
        var allowed = tolerance ?? DefaultTolerance;
        var asListed = Match(disc, release, new Timing(allowed, 1));
        if (!disc.IsPal)
            return asListed;

        // dvdcompare may list this edition's own PAL times, or film/NTSC times from another
        // release of it. Try both, and keep whichever finds more.
        var shortened = Match(disc, release, new Timing(allowed, PalSpeed)) with { PalAdjusted = true };
        return Better(shortened, asListed) ? shortened : asListed;
    }

    /// <summary>More extras found, or as many and more cuts of the film found by their listed running times.</summary>
    private static bool Better(MatchResult a, MatchResult b)
    {
        if (a.ExtrasFound != b.ExtrasFound)
            return a.ExtrasFound > b.ExtrasFound;
        return TimedCuts(a) > TimedCuts(b);

        static int TimedCuts(MatchResult match) =>
            match.Titles.Count(t => t.Role is TitleRole.Film or TitleRole.Version && t.Cut?.Duration is not null);
    }

    private static MatchResult Match(DiscInfo disc, DvdRelease release, Timing timing)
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
            .Select(g => (g.Disc, g.Extras, Assigned: Assign(titles, g.Extras, timing)))
            .OrderByDescending(g => g.Assigned.Count)
            .First();

        var byTitle = new Dictionary<int, TitleMatch>();
        foreach (var (title, extra) in best.Assigned)
        {
            var uncertain = best.Extras.Any(other => other != extra && timing.Fits(title.Duration, other.Duration))
                || titles.Any(other => other != title && timing.Fits(other.Duration, extra.Duration));
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Extra, extra, null, uncertain, null);
        }

        MarkPlayAllsAmongExtras(byTitle, best.Extras);

        var longest = titles.MaxBy(t => t.Duration);
        MarkPlayAllsBySegments(titles, byTitle, longest);
        MarkGroups(titles, byTitle, best.Extras, release.FilmVersions, longest, timing);

        var expectFilm = release.FilmVersions.Count == 0 || best.Disc is null || best.Assigned.Count == 0
            || release.FilmVersions.Any(v => v.Disc is null || v.Disc == best.Disc);
        if (expectFilm)
            MarkFilm(titles, byTitle, release.FilmVersions.Where(v => v.Disc is null || best.Disc is null || v.Disc == best.Disc).ToList(), timing);

        foreach (var title in titles.Where(t => !byTitle.ContainsKey(t.Index)))
        {
            var note = title.Duration >= FilmMinimum ? "A long title. Another cut of the film, or a long extra?" : null;
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Unknown, null, null, false, note);
        }

        // An extra is found if a title is it, or holds it.
        var found = byTitle.Values.SelectMany(m => m.Holds.Prepend(m.Extra)).OfType<ListedExtra>().ToHashSet();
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
    private static List<(DiscTitle Title, ListedExtra Extra)> Assign(IReadOnlyList<DiscTitle> titles, IReadOnlyList<ListedExtra> extras, Timing timing)
    {
        var candidates =
            from t in titles.Select((title, order) => (title, order))
            from e in extras.Select((extra, order) => (extra, order))
            let difference = timing.Difference(t.title.Duration, e.extra.Duration)
            where difference <= timing.Allowed(timing.OnDisc(e.extra.Duration))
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
    /// When they weren't, the title holds them all in one file.
    /// </summary>
    private static void MarkPlayAllsAmongExtras(Dictionary<int, TitleMatch> byTitle, IReadOnlyList<ListedExtra> extras)
    {
        var matched = byTitle.Values.Select(m => m.Extra).OfType<ListedExtra>().ToHashSet();
        foreach (var match in byTitle.Values.ToList())
        {
            var parent = match.Extra!;
            var children = ChildrenOf(parent, extras);
            if (children.Count == 0)
                continue;

            byTitle[match.Title.Index] = children.Any(matched.Contains)
                ? match with { Role = TitleRole.PlayAll, Note = PlaysNote(children.Count, children.Count) }
                : match with { Holds = children, Note = HoldsNote(parent, children, children.Count) };
        }
    }

    /// <summary>
    /// Titles as long as a run of the items nested under one listed extra, e.g. several deleted
    /// scenes authored as one title. If none of the run's items were found as titles of their own,
    /// the title holds them and takes the name of the extra they're listed under; if all were, it's
    /// a play-all of them. Only for titles nothing else claimed, never what may be the film, and
    /// only under extras no title matched by their own length (that title already holds the items).
    /// The allowed difference grows with the number of items summed, since each listed time is
    /// rounded. Runs at least two items long.
    /// </summary>
    private static void MarkGroups(
        IReadOnlyList<DiscTitle> titles, Dictionary<int, TitleMatch> byTitle, IReadOnlyList<ListedExtra> extras,
        IReadOnlyList<FilmVersion> cuts, DiscTitle? longest, Timing timing)
    {
        var open = titles.Where(t => !byTitle.ContainsKey(t.Index) && !MayBeTheFilm(t)).ToList();
        if (open.Count == 0)
            return;

        var longestOpen = open.Max(t => t.Duration);
        var matched = byTitle.Values.Select(m => m.Extra).OfType<ListedExtra>().ToHashSet();
        var candidates = new List<(DiscTitle Title, ListedExtra Parent, List<ListedExtra> Run, int ListedUnder, bool AllFound, TimeSpan Difference)>();
        foreach (var parent in extras.Where(e => !matched.Contains(e)))
        {
            var children = ChildrenOf(parent, extras);
            for (var first = 0; first < children.Count - 1; first++)
            {
                var expected = timing.OnDisc(children[first].Duration);
                var foundAlone = matched.Contains(children[first]) ? 1 : 0;
                for (var last = first + 1; last < children.Count; last++)
                {
                    var count = last - first + 1;
                    expected += timing.OnDisc(children[last].Duration);
                    foundAlone += matched.Contains(children[last]) ? 1 : 0;
                    var allowed = timing.Allowed(expected, count);
                    if (expected - allowed > longestOpen)
                        break;
                    if (foundAlone != 0 && foundAlone != count)
                        continue;

                    foreach (var title in open)
                    {
                        var difference = (title.Duration - expected).Duration();
                        if (difference <= allowed)
                            candidates.Add((title, parent, children.GetRange(first, count), children.Count, foundAlone > 0, difference));
                    }
                }
            }
        }

        // Closest first, then the longer run; the list's order already follows the disc's and dvdcompare's.
        var held = new HashSet<ListedExtra>();
        foreach (var c in candidates.OrderBy(c => c.Difference).ThenByDescending(c => c.Run.Count))
        {
            if (byTitle.ContainsKey(c.Title.Index))
                continue;

            if (c.AllFound)
            {
                byTitle[c.Title.Index] = new TitleMatch(c.Title, TitleRole.PlayAll, c.Parent, null, false, PlaysNote(c.Run.Count, c.ListedUnder));
            }
            else if (!c.Run.Any(held.Contains))
            {
                held.UnionWith(c.Run);
                byTitle[c.Title.Index] = new TitleMatch(c.Title, TitleRole.Extra, c.Parent, null, false, HoldsNote(c.Parent, c.Run, c.ListedUnder)) { Holds = c.Run };
            }
        }

        // The longest title, a copy of it, or a title with a listed cut's length.
        bool MayBeTheFilm(DiscTitle title) =>
            title.Duration >= FilmMinimum
            && (longest is not null && SameLength(title, longest)
                || cuts.Any(c => c.Duration is { } length && Close(title.Duration, timing.OnDisc(length), CutTolerance)));
    }

    /// <summary>The items nested directly under <paramref name="parent"/>, in listed order.</summary>
    private static List<ListedExtra> ChildrenOf(ListedExtra parent, IReadOnlyList<ListedExtra> extras) =>
        extras.Where(e => e.ParentTitle == parent.Title && e.Depth > parent.Depth).ToList();

    private static string PlaysNote(int count, int listedUnder) => count == listedUnder
        ? $"Plays the {count} items listed under it, which were also found on their own."
        : $"Plays {count} of the {listedUnder} items listed under it, which were also found on their own.";

    private static string HoldsNote(ListedExtra parent, IReadOnlyList<ListedExtra> run, int listedUnder)
    {
        var what = parent.Title.Contains("deleted", StringComparison.OrdinalIgnoreCase) ? "deleted scenes"
            : parent.Title.Contains("scene", StringComparison.OrdinalIgnoreCase) ? "scenes"
            : "items";
        return run.Count == listedUnder
            ? $"Holds the {run.Count} {what} listed under it, as one file."
            : $"Holds {run.Count} of the {listedUnder} {what} listed under it ({run[0].Title} to {run[^1].Title}), as one file.";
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

    private static void MarkFilm(IReadOnlyList<DiscTitle> titles, Dictionary<int, TitleMatch> byTitle, IReadOnlyList<FilmVersion> cuts, Timing timing)
    {
        var candidates = titles.Where(t => !byTitle.ContainsKey(t.Index) && t.Duration >= FilmMinimum).ToList();
        if (candidates.Count == 0)
            return;

        // Cuts with listed running times: match each to the closest long title.
        var timedCuts = cuts.Where(c => c.Duration is not null).DistinctBy(c => c.Label, StringComparer.OrdinalIgnoreCase).ToList();
        var matchedCuts = new List<(DiscTitle Title, FilmVersion Cut)>();
        foreach (var cut in timedCuts)
        {
            var length = timing.OnDisc(cut.Duration!.Value);
            var title = candidates
                .Where(t => matchedCuts.All(m => m.Title != t) && Close(t.Duration, length, CutTolerance))
                .MinBy(t => (t.Duration - length).Duration());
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

    /// <summary>
    /// How listed running times are compared with the disc's: within <paramref name="Tolerance"/>,
    /// after scaling them by <paramref name="Speed"/> (1, or <see cref="PalSpeed"/> for film or NTSC
    /// times on a PAL disc).
    /// </summary>
    private readonly record struct Timing(TimeSpan Tolerance, double Speed)
    {
        private bool Scaled => Speed != 1;

        /// <summary>A listed running time as it plays on this disc.</summary>
        public TimeSpan OnDisc(TimeSpan listed) => Scaled ? TimeSpan.FromSeconds(listed.TotalSeconds * Speed) : listed;

        /// <summary>How far a title may be from <paramref name="expected"/> (already scaled), the sum of <paramref name="items"/> listed times.</summary>
        public TimeSpan Allowed(TimeSpan expected, int items = 1)
        {
            var allowed = Tolerance * Math.Min(1 + (items - 1) / 2.0, MaxGroupTolerances);
            return Scaled ? allowed + TimeSpan.FromSeconds(expected.TotalSeconds * PalSlack) : allowed;
        }

        public TimeSpan Difference(TimeSpan title, TimeSpan listed) => (title - OnDisc(listed)).Duration();

        public bool Fits(TimeSpan title, TimeSpan listed) => Difference(title, listed) <= Allowed(OnDisc(listed));
    }
}
