using System.Globalization;
using System.Text.RegularExpressions;

namespace Extras.Core.Output;

/// <summary>
/// Which episode of a show a title is: season 1 episode 3, or for one title that holds two
/// episodes, season 1 episodes 3 to 4. Season 0 holds specials, as every supported media server
/// expects.
/// </summary>
/// <param name="Season">The season, from 0 (specials).</param>
/// <param name="Episode">The (first) episode, from 0.</param>
/// <param name="LastEpisode">The last episode when the title holds several in a row; otherwise null.</param>
public sealed partial record EpisodeNumber(int Season, int Episode, int? LastEpisode = null)
{
    // "S01E03", "s1e3", "S01E03-E04", "S01E03E04", "S01E03-04", "S01E03 - E04". Not "S01E03 - 24 Hours":
    // a number after spaces only counts with an E before it.
    [GeneratedRegex(@"(?<![A-Za-z0-9])S(?<season>\d{1,4})[ ._-]*E(?<episode>\d{1,4})(?:(?:-?E|-)(?<last>\d{1,4})|[ ._]*-[ ._]*E(?<last>\d{1,4}))*(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex SxxEyy();

    // "1x03" or "1x03-1x04".
    [GeneratedRegex(@"(?<![A-Za-z0-9])(?<season>\d{1,2})x(?<episode>\d{1,4})(?:-(?:\d{1,2}x)?(?<last>\d{1,4}))?(?![0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex NxNN();

    /// <summary>True for season 0, where specials go.</summary>
    public bool IsSpecial => Season == 0;

    /// <summary>How many episodes the title holds.</summary>
    public int Count => LastEpisode is { } last ? last - Episode + 1 : 1;

    /// <summary>"S01E03", or "S01E03-E04" for a title holding two episodes.</summary>
    public string Code => LastEpisode is { } last
        ? $"S{Season:00}E{Episode:00}-E{last:00}"
        : $"S{Season:00}E{Episode:00}";

    public override string ToString() => Code;

    /// <summary>True when this title holds episode <paramref name="episode"/> of season <paramref name="season"/>.</summary>
    public bool Covers(int season, int episode) => season == Season && episode >= Episode && episode <= (LastEpisode ?? Episode);

    /// <summary>True when the two share any episode.</summary>
    public bool Overlaps(EpisodeNumber other) =>
        other.Season == Season && other.Episode <= (LastEpisode ?? Episode) && Episode <= (other.LastEpisode ?? other.Episode);

    /// <summary>The same number of episodes, starting at <paramref name="episode"/>.</summary>
    public EpisodeNumber StartingAt(int episode) =>
        new(Season, episode, LastEpisode is null ? null : episode + Count - 1);

    /// <summary>
    /// Reads what someone typed: "S01E03", "s1e3", "S01E03-E04", "1x03". A bare number ("3") is an
    /// episode of <paramref name="defaultSeason"/>, when one is given.
    /// </summary>
    public static bool TryParse(string? text, out EpisodeNumber number, int? defaultSeason = null)
    {
        number = null!;
        var trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0)
            return false;

        if (defaultSeason is { } season && int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var bare))
        {
            number = new EpisodeNumber(season, bare);
            return true;
        }

        var match = SxxEyy().Match(trimmed);
        if (!match.Success || match.Index != 0 || match.Length != trimmed.Length)
            match = NxNN().Match(trimmed);
        if (!match.Success || match.Index != 0 || match.Length != trimmed.Length)
            return false;

        return FromMatch(match) is { } parsed && (number = parsed) is not null;
    }

    /// <summary>
    /// The episode numbers written in a file name ("Show (2005) S01E03 Pilot.mkv" holds S01E03),
    /// in either notation. Empty when it has none.
    /// </summary>
    public static IReadOnlyList<EpisodeNumber> FindIn(string fileName)
    {
        var found = new List<EpisodeNumber>();
        foreach (Match match in SxxEyy().Matches(fileName))
        {
            if (FromMatch(match) is { } number)
                found.Add(number);
        }

        if (found.Count == 0)
        {
            foreach (Match match in NxNN().Matches(fileName))
            {
                if (FromMatch(match) is { } number)
                    found.Add(number);
            }
        }

        return found;
    }

    private static EpisodeNumber? FromMatch(Match match)
    {
        var season = int.Parse(match.Groups["season"].Value, CultureInfo.InvariantCulture);
        var episode = int.Parse(match.Groups["episode"].Value, CultureInfo.InvariantCulture);
        int? last = null;
        var lasts = match.Groups["last"].Captures;
        if (lasts.Count > 0)
        {
            var value = int.Parse(lasts[^1].Value, CultureInfo.InvariantCulture);
            if (value > episode)
                last = value;
        }

        return new EpisodeNumber(season, episode, last);
    }
}
