using System.Globalization;
using System.Text.RegularExpressions;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Extras.Core.TheDiscDb;

namespace Extras.Core.Matching;

/// <summary>One episode in a show's episode guide (from TVmaze).</summary>
/// <param name="Runtime">The guide's running time. TVmaze gives the length of the broadcast slot, not of the episode, so it's only a rough check.</param>
public sealed record GuideEpisode(int Season, int Number, string Name, TimeSpan? Runtime);

/// <summary>
/// Names a TV disc's titles as episodes: from the disc's TheDiscDB entry, when it has one, or
/// otherwise by numbering the disc's episode-length titles in disc order, from a starting
/// episode the user can change.
/// </summary>
public static partial class EpisodeMatcher
{
    /// <summary>Shorter titles are never taken for episodes (menus, logos, trailers, short extras).</summary>
    public static readonly TimeSpan ShortestEpisode = TimeSpan.FromMinutes(5);

    /// <summary>Titles count as the same length as the episodes when within this factor of each other.</summary>
    private const double SimilarLength = 1.3;

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    // ---- From TheDiscDB ----

    /// <summary>
    /// The disc's titles named from its TheDiscDB entry: each episode with its season and episode
    /// number (and name, where the entry gives one), each extra with its type. Titles are paired
    /// the way <see cref="TheDiscDbMatcher"/> pairs a film's (playlist, size and length, never
    /// title number). Null when the entry doesn't line up with the disc as scanned: none of its
    /// named titles were found, or it lists episodes and none were found.
    /// </summary>
    public static MatchResult? Match(DiscInfo disc, KnownDisc known, TimeSpan minimumLength = default, TimeSpan? tolerance = null)
    {
        var titles = disc.Titles;
        var pairs = TheDiscDbMatcher.Pair(titles, known.Titles, tolerance);
        if (!pairs.Values.Any(k => k.IsNamed))
            return null;
        if (known.Titles.Any(k => EpisodeOf(k) is not null) && !pairs.Values.Any(k => EpisodeOf(k) is not null))
            return null;

        var byTitle = new Dictionary<int, TitleMatch>();
        var extras = known.Titles
            .Where(k => k.IsNamed && EpisodeOf(k) is null)
            .ToDictionary(k => k, TheDiscDbMatcher.ToExtra);
        foreach (var title in titles)
        {
            if (!pairs.TryGetValue(title.Index, out var entry))
                continue;
            if (EpisodeOf(entry) is { } number)
                byTitle[title.Index] = new TitleMatch(title, TitleRole.Episode, Named(entry.Name, entry.Duration), null, false, null) { Episode = number };
            else if (extras.TryGetValue(entry, out var extra))
                byTitle[title.Index] = new TitleMatch(title, TitleRole.Extra, extra, null, false, null);
        }

        // Play-alls are often the longest title on a TV disc, so none is spared.
        TitleMatcher.MarkPlayAllsBySegments(titles, byTitle, longest: null);

        foreach (var title in titles.Where(t => !byTitle.ContainsKey(t.Index)))
        {
            var note = title.Duration >= ShortestEpisode * 3 ? "A long title TheDiscDB doesn't name. An episode, or a long extra?" : null;
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Unknown, null, null, false, note);
        }

        var found = pairs.Values.ToHashSet();
        var notFound = extras
            .Where(e => !found.Contains(e.Key) && e.Key.Duration >= minimumLength)
            .Select(e => e.Value)
            .ToList();
        return new MatchResult(titles.Select(t => byTitle[t.Index]).ToList(), known.Describe, extras.Values.ToList(), notFound, NameSource.TheDiscDb);
    }

    /// <summary>
    /// The episode a TheDiscDB title is, when it's an episode with a season and an episode number.
    /// The episode may be a range ("1-2", "1, 2"), for one title holding two episodes.
    /// </summary>
    internal static EpisodeNumber? EpisodeOf(KnownTitle entry)
    {
        if (!entry.ItemType.Equals(KnownTitle.EpisodeType, StringComparison.OrdinalIgnoreCase))
            return null;
        if (!int.TryParse(entry.Season?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var season))
            return null;

        var numbers = Digits().Matches(entry.Episode ?? "").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
        if (numbers.Count == 0)
            return null;

        var first = numbers[0];
        var last = numbers[^1];
        var isRange = last > first && (numbers.Count == 2 || numbers.Zip(numbers.Skip(1)).All(p => p.Second == p.First + 1));
        return new EpisodeNumber(season, first, isRange ? last : null);
    }

    // ---- In disc order ----

    /// <summary>
    /// Numbers the disc's episode-length titles in disc order, from <paramref name="first"/>, and
    /// names them from <paramref name="guide"/> where it has that episode. Play-alls (a title as
    /// long as several others in a row, or made of their segments) and very short titles are left
    /// out. Running times in the guide aren't used for matching: TVmaze gives broadcast slot
    /// lengths, not real ones.
    /// </summary>
    /// <param name="first">The season, and the episode the first episode-length title is.</param>
    /// <param name="guide">The season's episodes; empty when there's no guide, so every episode is unnamed.</param>
    /// <param name="describe">What the names are from, for the checklist, e.g. "Example Show, season 2".</param>
    public static MatchResult Assign(DiscInfo disc, EpisodeNumber first, IReadOnlyList<GuideEpisode> guide, string? describe = null)
    {
        var titles = disc.Titles;
        var byTitle = new Dictionary<int, TitleMatch>();
        var episodes = FindEpisodes(titles, byTitle);

        var season = first.Season;
        var names = guide.Where(g => g.Season == season).DistinctBy(g => g.Number).ToDictionary(g => g.Number, g => g.Name);
        int? lastInGuide = names.Count > 0 ? names.Keys.Max() : null;

        var next = first.Episode;
        foreach (var title in episodes)
        {
            if (lastInGuide is { } last && next > last)
            {
                byTitle[title.Index] = new TitleMatch(title, TitleRole.Unknown, null, null, false,
                    $"As long as the episodes, but season {season} has only {last} episodes. An extra, or another season's episode?");
                continue;
            }

            var number = new EpisodeNumber(season, next++);
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Episode, Named(names.GetValueOrDefault(number.Episode, ""), title.Duration), null, false, null)
            {
                Episode = number,
            };
        }

        var typical = Median(episodes);
        foreach (var title in titles.Where(t => !byTitle.ContainsKey(t.Index)))
        {
            var note = typical is { } length && title.Duration.TotalSeconds > length.TotalSeconds * SimilarLength
                ? "Longer than the episodes: two episodes in one, a special, or an extra?"
                : null;
            byTitle[title.Index] = new TitleMatch(title, TitleRole.Unknown, null, null, false, note);
        }

        return new MatchResult(titles.Select(t => byTitle[t.Index]).ToList(), describe, [], [], NameSource.TvMaze);
    }

    /// <summary>
    /// The disc's episodes, in disc order: the biggest group of titles of about the same length,
    /// once play-alls (marked in <paramref name="byTitle"/>) and titles under
    /// <see cref="ShortestEpisode"/> are set aside. "Biggest" is by total running time, so four
    /// 22-minute episodes beat six 10-minute featurettes, and any group of two or more beats a
    /// single title.
    /// </summary>
    internal static IReadOnlyList<DiscTitle> FindEpisodes(IReadOnlyList<DiscTitle> titles, Dictionary<int, TitleMatch> byTitle)
    {
        TitleMatcher.MarkPlayAllsBySegments(titles, byTitle, longest: null);

        var candidates = titles.Where(t => !byTitle.ContainsKey(t.Index) && t.Duration >= ShortestEpisode).OrderBy(t => t.Index).ToList();
        foreach (var title in candidates.OrderByDescending(t => t.Duration).ToList())
        {
            var others = candidates.Where(o => o != title && !byTitle.ContainsKey(o.Index)).ToList();
            if (PlaysInARow(title, others) is { } count)
                byTitle[title.Index] = new TitleMatch(title, TitleRole.PlayAll, null, null, false, $"As long as {count} other titles in a row: it plays them one after another.");
        }

        var open = candidates.Where(t => !byTitle.ContainsKey(t.Index)).ToList();
        if (open.Count == 0)
            return [];

        return open
            .Select(center => open.Where(t => Similar(t.Duration, center.Duration)).ToList())
            .OrderByDescending(group => group.Count >= 2)
            .ThenByDescending(group => group.Sum(t => t.Duration.TotalSeconds))
            .First();
    }

    /// <summary>
    /// How many of <paramref name="others"/>, one after another in disc order, add up to
    /// <paramref name="title"/>'s length; null when no run of two or more does. A play-all plays
    /// the same video, so the lengths agree to a second or two per title.
    /// </summary>
    private static int? PlaysInARow(DiscTitle title, IReadOnlyList<DiscTitle> others)
    {
        for (var start = 0; start < others.Count; start++)
        {
            var sum = TimeSpan.Zero;
            for (var end = start; end < others.Count; end++)
            {
                sum += others[end].Duration;
                var count = end - start + 1;
                var allowed = TimeSpan.FromSeconds(Math.Max(3, 2 * count));
                if (count >= 2 && (sum - title.Duration).Duration() <= allowed)
                    return count;
                if (sum > title.Duration + allowed)
                    break;
            }
        }

        return null;
    }

    /// <summary>
    /// A warning when the guide's running times are far from the disc's episodes (more than half
    /// again, or under half): probably the wrong show or season. Null when they're close enough,
    /// or either is unknown. Slot lengths run longer than episodes (a 60-minute slot holds about
    /// 43 minutes), so only big differences count.
    /// </summary>
    public static string? CheckRuntimes(MatchResult match, IReadOnlyList<GuideEpisode> guide, int season)
    {
        var onDisc = Median(match.Titles.Where(t => t.Role == TitleRole.Episode).Select(t => t.Title).ToList());
        var runtimes = guide.Where(g => g.Season == season && g.Runtime is not null).Select(g => g.Runtime!.Value.TotalSeconds).Order().ToList();
        if (onDisc is not { } disc || runtimes.Count == 0)
            return null;

        var listed = runtimes[runtimes.Count / 2];
        var ratio = disc.TotalSeconds / listed;
        if (ratio is >= 0.5 and <= 1.5)
            return null;

        return $"TVmaze lists season {season}'s episodes at about {Math.Round(listed / 60)} minutes, but this disc's are about {Math.Round(disc.TotalMinutes)}. Check it's the right show and season.";
    }

    private static bool Similar(TimeSpan a, TimeSpan b)
    {
        var longer = Math.Max(a.TotalSeconds, b.TotalSeconds);
        var shorter = Math.Min(a.TotalSeconds, b.TotalSeconds);
        return shorter > 0 && longer / shorter <= SimilarLength;
    }

    private static TimeSpan? Median(IReadOnlyList<DiscTitle> titles) =>
        titles.Count == 0 ? null : titles.Select(t => t.Duration).Order().ElementAt(titles.Count / 2);

    /// <summary>An episode's name as a listed item, so the checklist and plan read it like an extra's.</summary>
    private static ListedExtra Named(string name, TimeSpan duration)
    {
        var trimmed = (name ?? "").Trim();
        return new ListedExtra(FileNamer.ToSafeName(trimmed), trimmed, duration, 0, null, null, null);
    }
}
