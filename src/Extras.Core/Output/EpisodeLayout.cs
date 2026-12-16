using Extras.Core.Output.MediaServers;

namespace Extras.Core.Output;

/// <summary>
/// Plans where each file goes inside one show's folder, the way the chosen media server expects
/// (<see cref="MediaServerProfile"/>). For Jellyfin:
/// <code>
/// Example Show (2005)/
///   Season 01/
///     Example Show (2005) S01E03 The Lighthouse.mkv     an episode
///     Example Show (2005) S01E04-E05 Two Parter.mkv     one title holding two episodes
///     featurettes/Making the Season.mkv                 extras, when the disc is all one season
///   Season 00/Example Show (2005) S00E01 Christmas.mkv  specials
///   featurettes/...                                     extras for a disc of several seasons
/// </code>
/// Names are kept unique within the plan. Clashes with files already on disk are handled when
/// each file is saved, by <see cref="LibraryWriter"/>.
/// </summary>
public sealed class EpisodeLayout
{
    private const string Extension = ".mkv";

    /// <summary>The video files a folder may already hold episodes as.</summary>
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".m4v", ".avi", ".ts", ".m2ts", ".mov", ".wmv", ".mpg", ".mpeg", ".webm", ".iso",
    };

    private readonly HashSet<string> _planned = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, IReadOnlyList<EpisodeNumber>> _saved = [];

    /// <param name="showFolder">The show's folder, e.g. ".../TV Shows/Example Show (2005)".</param>
    /// <param name="profile">The media server to lay it out for; Jellyfin if not given.</param>
    /// <param name="extrasSeason">The one season this disc's episodes belong to, if they all do: its folder takes the extras where the server allows.</param>
    public EpisodeLayout(string showFolder, MediaServerProfile? profile = null, int? extrasSeason = null)
    {
        ShowFolder = showFolder.TrimEnd('/', '\\');
        FolderName = Path.GetFileName(ShowFolder);
        Profile = profile ?? MediaServerProfile.Jellyfin;
        ExtrasSeason = Profile.SeasonExtras ? extrasSeason : null;
    }

    /// <summary>The show's folder.</summary>
    public string ShowFolder { get; }

    /// <summary>Its name, "Show (Year)", which every episode's file name starts with.</summary>
    public string FolderName { get; }

    public MediaServerProfile Profile { get; }

    /// <summary>The season whose folder holds the disc's extras, or null when they go in the show's folder.</summary>
    public int? ExtrasSeason { get; }

    /// <summary>A season's folder, e.g. ".../Example Show (2005)/Season 01".</summary>
    public string SeasonFolder(int season) => Path.Combine(ShowFolder, Profile.SeasonFolder(season));

    /// <summary>
    /// An episode's path, e.g. "Season 01/Example Show (2005) S01E03 The Lighthouse.mkv". Two titles
    /// given the same number in one plan get "(2)" on the second, so neither is lost.
    /// </summary>
    public string Episode(EpisodeNumber number, string? title)
    {
        var name = FileNamer.ToSafeName(title ?? "");
        var stem = Profile.EpisodeName(FolderName, number, name);
        var path = PathFor(SeasonFolder(number.Season), stem);
        for (var n = 2; !_planned.Add(path); n++)
            path = PathFor(SeasonFolder(number.Season), $"{stem} ({n})");
        return path;
    }

    /// <summary>An extra's path: in the season's extras folders, or the show's (see <see cref="ExtrasSeason"/>).</summary>
    public string Extra(string title, ExtraKind kind)
    {
        var name = FileNamer.ToSafeName(title);
        if (name.Length == 0)
            name = "Extra";

        var folder = ExtrasSeason is { } season ? SeasonFolder(season) : ShowFolder;
        var path = PathFor(folder, Profile.ExtraPath(name, kind));
        for (var n = 2; !_planned.Add(path); n++)
            path = PathFor(folder, Profile.ExtraPath($"{name} ({n})", kind));
        return path;
    }

    /// <summary>
    /// True when a video in the season's folder already holds any of these episodes, whatever
    /// else its name says ("S01E03" in "Example Show S01E03.mkv" or "Example Show - s01e03 - Pilot.mp4").
    /// </summary>
    public bool IsSaved(EpisodeNumber number) => SavedIn(number.Season).Any(saved => saved.Overlaps(number));

    /// <summary>
    /// The first episode of <paramref name="season"/> that isn't saved yet: 1 for a new season,
    /// 5 when episodes 1 to 4 are there.
    /// </summary>
    public int FirstUnsaved(int season)
    {
        var saved = SavedIn(season);
        var episode = 1;
        while (saved.Any(s => s.Covers(season, episode)))
            episode++;
        return episode;
    }

    /// <summary>How many of the season's episodes are already saved.</summary>
    public int SavedCount(int season) =>
        SavedIn(season).SelectMany(s => Enumerable.Range(s.Episode, s.Count)).Distinct().Count();

    private IReadOnlyList<EpisodeNumber> SavedIn(int season)
    {
        if (_saved.TryGetValue(season, out var known))
            return known;

        var found = new List<EpisodeNumber>();
        var folder = SeasonFolder(season);
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    if (VideoExtensions.Contains(Path.GetExtension(file)))
                        found.AddRange(EpisodeNumber.FindIn(Path.GetFileNameWithoutExtension(file)).Where(n => n.Season == season));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An unreadable folder counts as empty: nothing is unticked by mistake.
        }

        return _saved[season] = found;
    }

    private static string PathFor(string folder, string relativeName) => Path.Combine(folder, relativeName + Extension);
}
