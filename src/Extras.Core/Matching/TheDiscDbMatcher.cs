using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Extras.Core.TheDiscDb;

namespace Extras.Core.Matching;

/// <summary>
/// Names a disc's titles from its TheDiscDB entry. TheDiscDB lists the disc as MakeMKV saw it
/// for whoever added it, so each title is paired by what's the same on every copy of the disc:
/// the playlist it plays, its size and its length. Title numbers aren't used, since this scan
/// skips short titles that the entry may include.
/// </summary>
public static class TheDiscDbMatcher
{
    /// <summary>
    /// Both lengths come from MakeMKV, so they agree; this allows for rounding. settings.json can
    /// change it ("MatchToleranceSeconds", shared with <see cref="TitleMatcher"/>).
    /// </summary>
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The disc's titles, named from <paramref name="known"/>. Null when the entry doesn't line
    /// up with the disc as scanned: none of its named titles were found, or it names the film
    /// and the film wasn't found. Then the names are better found another way.
    /// </summary>
    /// <param name="minimumLength">The scan's minimum title length: named titles shorter than this were never looked for, so they don't count as missing.</param>
    /// <param name="tolerance">How far apart two lengths may be and still be the same; <see cref="DefaultTolerance"/> if null.</param>
    public static MatchResult? Match(DiscInfo disc, KnownDisc known, TimeSpan minimumLength = default, TimeSpan? tolerance = null)
    {
        var titles = disc.Titles;
        var pairs = Pair(titles, known.Titles, tolerance);

        if (!pairs.Values.Any(k => k.IsNamed))
            return null;
        if (known.Titles.Any(k => k.IsMainMovie) && !pairs.Values.Any(k => k.IsMainMovie))
            return null;

        var byTitle = new Dictionary<int, TitleMatch>();
        var film = MarkFilm(titles, pairs, known, byTitle);

        // Each named extra once, in TheDiscDB's order, so the checklist can say what's missing.
        var extras = known.Titles
            .Where(k => k.IsNamed && !k.IsMainMovie)
            .ToDictionary(k => k, ToExtra);
        foreach (var title in titles)
        {
            if (pairs.TryGetValue(title.Index, out var entry) && extras.TryGetValue(entry, out var extra))
                byTitle[title.Index] = new TitleMatch(title, TitleRole.Extra, extra, null, false, null);
        }

        TitleMatcher.MarkPlayAllsBySegments(titles, byTitle, titles.MaxBy(t => t.Duration));

        foreach (var title in titles.Where(t => !byTitle.ContainsKey(t.Index)))
        {
            if (film is not null && title.Duration >= TitleMatcher.FilmMinimum && (title.Duration - film.Duration).Duration() <= TimeSpan.FromSeconds(60))
            {
                byTitle[title.Index] = new TitleMatch(title, TitleRole.Duplicate, null, null, false, "Same length as the film: usually the film again.");
                continue;
            }

            var note = title.Duration >= TitleMatcher.FilmMinimum ? "A long title TheDiscDB doesn't name. Another cut of the film, or a long extra?" : null;
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Unknown, null, null, false, note);
        }

        var found = pairs.Values.ToHashSet();
        var listed = extras.Values.ToList();
        var notFound = extras
            .Where(e => !found.Contains(e.Key) && e.Key.Duration >= minimumLength)
            .Select(e => e.Value)
            .ToList();

        return new MatchResult(titles.Select(t => byTitle[t.Index]).ToList(), known.Describe, listed, notFound, NameSource.TheDiscDb);
    }

    /// <summary>
    /// Pairs each scanned title with at most one entry title, strongest evidence first: same
    /// playlist and same size; same playlist and length; same size and length; same segments
    /// and length. Length alone is never enough, since discs carry many clips of the same length.
    /// </summary>
    internal static Dictionary<int, KnownTitle> Pair(IReadOnlyList<DiscTitle> titles, IReadOnlyList<KnownTitle> known, TimeSpan? tolerance = null)
    {
        var allowed = tolerance ?? DefaultTolerance;
        var candidates =
            from title in titles
            from entry in known
            let sameSource = entry.SourceFile.Length > 0 && title.SourceFile.Trim().Equals(entry.SourceFile.Trim(), StringComparison.OrdinalIgnoreCase)
            let sameSize = entry.SizeBytes > 0 && title.SizeBytes == entry.SizeBytes
            let sameLength = (title.Duration - entry.Duration).Duration() <= allowed
            let strength = sameSource && sameSize ? 0
                : sameSource && sameLength ? 1
                : sameSize && sameLength ? 2
                : sameLength && SameSegments(title.Segments, entry.SegmentMap) ? 3
                : -1
            where strength >= 0
            orderby strength, title.Index, entry.Index
            select (title, entry);

        var pairs = new Dictionary<int, KnownTitle>();
        var used = new HashSet<KnownTitle>();
        foreach (var (title, entry) in candidates)
        {
            if (pairs.ContainsKey(title.Index) || used.Contains(entry))
                continue;
            pairs[title.Index] = entry;
            used.Add(entry);
        }

        return pairs;
    }

    /// <summary>Equal segment lists, when neither was cut short by MakeMKV ("...").</summary>
    private static bool SameSegments(string ours, string theirs)
    {
        if (ours.Length == 0 || theirs.Length == 0 || ours.TrimEnd().EndsWith("...") || theirs.TrimEnd().EndsWith("..."))
            return false;
        return DiscTitle.ParseSegments(ours).SetEquals(DiscTitle.ParseSegments(theirs));
    }

    /// <summary>
    /// Marks the film, and any other cuts: titles TheDiscDB calls the main movie. One named just
    /// for the film is the film itself; one named otherwise ("Extended Cut") is a cut, saved as
    /// a version beside it; a second one with the same name is the film again.
    /// </summary>
    private static DiscTitle? MarkFilm(IReadOnlyList<DiscTitle> titles, Dictionary<int, KnownTitle> pairs, KnownDisc known, Dictionary<int, TitleMatch> byTitle)
    {
        var mains = titles
            .Where(t => pairs.TryGetValue(t.Index, out var k) && k.IsMainMovie)
            .Select(t => (Title: t, Label: CutLabel(pairs[t.Index], known.Film)))
            .OrderBy(m => m.Label is not null)
            .ThenBy(m => m.Title.Index)
            .ToList();
        if (mains.Count == 0)
            return null;

        var (film, filmLabel) = mains[0];
        byTitle[film.Index] = new TitleMatch(film, TitleRole.Film, null, filmLabel is null ? null : new FilmVersion(filmLabel, film.Duration, null), false, null);

        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (filmLabel is not null)
            labels.Add(filmLabel);
        foreach (var (title, label) in mains.Skip(1))
        {
            byTitle[title.Index] = label is not null && labels.Add(label)
                ? new TitleMatch(title, TitleRole.Version, null, new FilmVersion(label, title.Duration, null), false, null)
                : new TitleMatch(title, TitleRole.Duplicate, null, null, false, "TheDiscDB lists this as the film too: usually the same film again.");
        }

        return film;
    }

    /// <summary>A main movie's name when it says which cut it is; null when it's just the film's name.</summary>
    private static string? CutLabel(KnownTitle entry, FilmTitle film)
    {
        var name = entry.Name.Trim();
        if (name.Length == 0 || Simplify(name) == Simplify(film.Name) || new FilmVersion(name, null, null).IsGeneric)
            return null;
        return FileNamer.ToSafeName(name);
    }

    /// <summary>Letters and digits only, so "E.T. The Extra-Terrestrial" equals "E.T. the Extra-Terrestrial".</summary>
    private static string Simplify(string text) =>
        new string(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static ListedExtra ToExtra(KnownTitle entry)
    {
        var name = entry.Name.Length > 0 ? entry.Name : Fallback(entry);
        if (entry.ItemType.Equals(KnownTitle.EpisodeType, StringComparison.OrdinalIgnoreCase) && entry.Episode is not null)
            name = int.TryParse(entry.Season, out var season) && int.TryParse(entry.Episode, out var episode)
                ? $"S{season:00}E{episode:00} {name}"
                : $"Episode {entry.Episode} {name}";

        return new ListedExtra(FileNamer.ToSafeName(name), name, entry.Duration, 0, null, null, null, KindFor(entry.ItemType));
    }

    /// <summary>
    /// The Jellyfin folder for a TheDiscDB type, when the type says. Null for a plain "Extra" (and
    /// "Music"), whose folder is worked out from its name.
    /// </summary>
    internal static ExtraKind? KindFor(string itemType)
    {
        return itemType switch
        {
            _ when Is(KnownTitle.DeletedSceneType) => ExtraKind.DeletedScenes,
            _ when Is(KnownTitle.TrailerType) => ExtraKind.Trailers,
            _ when Is(KnownTitle.FeaturetteType) => ExtraKind.Featurettes,
            _ when Is(KnownTitle.InterviewType) => ExtraKind.Interviews,
            _ when Is(KnownTitle.SceneType) => ExtraKind.Scenes,
            _ when Is(KnownTitle.ShortType) => ExtraKind.Shorts,
            _ when Is(KnownTitle.EpisodeType) || Is(KnownTitle.OtherType) => ExtraKind.Other,
            _ => null,
        };

        bool Is(string type) => itemType.Equals(type, StringComparison.OrdinalIgnoreCase);
    }

    private static string Fallback(KnownTitle entry) =>
        entry.ItemType.Length == 0 || entry.ItemType.Equals(KnownTitle.MainMovieType, StringComparison.OrdinalIgnoreCase)
            ? "Extra"
            : KnownTitle.LabelFor(entry.ItemType);
}
