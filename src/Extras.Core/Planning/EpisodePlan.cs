using Extras.Core.DvdCompare;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Planning;

/// <summary>The TV show a disc belongs to.</summary>
/// <param name="Title">The show's name and year, e.g. "Example Show (2005)", which names its folder.</param>
/// <param name="Guide">Its episodes, by season, to name episodes from when they're renumbered; empty without a guide.</param>
/// <param name="GuideSource">Where the guide came from ("TVmaze"), for the credit shown with its names; null without one.</param>
public sealed record TvShow(FilmTitle Title, IReadOnlyList<GuideEpisode> Guide, string? GuideSource = null)
{
    /// <summary>The show's folder name, "Example Show (2005)".</summary>
    public string FolderName => FileNamer.ToSafeName(Title.DisplayName);

    /// <summary>The guide's name for an episode, or null when it doesn't have it.</summary>
    public string? NameOf(int season, int episode) =>
        Guide.FirstOrDefault(g => g.Season == season && g.Number == episode)?.Name;
}

/// <summary>
/// A TV disc's plan: the same plan as a film's, laid out by <see cref="EpisodeLayout"/> inside the
/// show's folder instead. <see cref="MovieFolder"/> is then the show's folder, which is where
/// <see cref="LibraryWriter"/> is started: season folders and extras folders are inside it.
/// </summary>
public sealed partial class RipPlan
{
    /// <summary>The TV show, for a TV disc; null for a film.</summary>
    public TvShow? Show { get; private set; }

    /// <summary>True for a TV disc, saved in a show's folder by season.</summary>
    public bool IsTv => Show is not null;

    /// <param name="match">The disc's titles: episodes, extras and the rest.</param>
    /// <param name="show">The show they're from.</param>
    /// <param name="showFolder">The show's folder.</param>
    /// <param name="profile">The media server the library is for; Jellyfin if not given.</param>
    public static RipPlan CreateForShow(MatchResult match, TvShow show, string showFolder, MediaServerProfile? profile = null) =>
        new(showFolder, match.Titles.Select(m => new PlannedTitle(m)).ToList(), match, profile ?? MediaServerProfile.Jellyfin)
        {
            Show = show,
        };

    /// <summary>The disc's episodes, ticked or not, in disc order.</summary>
    public IReadOnlyList<PlannedTitle> Episodes => Titles.Where(t => t.Role == PlannedRole.Episode && t.Episode is not null).OrderBy(t => t.Title.Index).ToList();

    /// <summary>
    /// The one season all of the disc's episodes belong to, whose folder takes its extras where the
    /// server allows; null when they're from several seasons (or there are none), so the extras go
    /// with the show.
    /// </summary>
    public int? ExtrasSeason => Episodes.Select(t => t.Episode!.Season).Distinct().ToList() is [var season] ? season : null;

    /// <summary>The layout for this show, including what's already saved in its season folders.</summary>
    public EpisodeLayout Layout() => new(MovieFolder, Profile, ExtrasSeason);

    private IReadOnlyDictionary<PlannedTitle, string> EpisodePaths()
    {
        var layout = Layout();
        var paths = new Dictionary<PlannedTitle, string>();
        foreach (var title in Titles.OrderBy(t => !t.Ticked).ThenBy(t => t.Role != PlannedRole.Episode).ThenBy(t => t.Title.Index))
        {
            paths[title] = title is { Role: PlannedRole.Episode, Episode: { } number }
                ? layout.Episode(number, title.Name)
                : layout.Extra(title.Name.Length > 0 ? title.Name : $"Title {title.Title.Index}", title.Kind);
        }

        return paths;
    }

    /// <summary>
    /// An episode is already saved when a video in its season's folder has its number, whatever
    /// else the file is called. Anything else, when its file is there.
    /// </summary>
    private bool IsSaved(PlannedTitle title, string path, EpisodeLayout? layout = null) =>
        title is { Role: PlannedRole.Episode, Episode: { } number } && Show is not null
            ? (layout ?? Layout()).IsSaved(number)
            : File.Exists(path);

    /// <summary>Makes <paramref name="title"/> this episode, and ticks it. Its name comes from the guide unless the user typed one.</summary>
    public void MakeEpisode(PlannedTitle title, EpisodeNumber number)
    {
        title.Role = PlannedRole.Episode;
        title.Episode = number;
        if (!title.Renamed)
            title.Name = GuideName(number) ?? OriginalName(title, number);
        title.Ticked = true;
        title.AlreadySaved = false;
    }

    /// <summary>
    /// Numbers the disc's episodes again, in disc order, from <paramref name="first"/> (each keeps
    /// the number of episodes it holds). Names follow from the guide, except ones the user typed.
    /// Then rechecks which are already saved: those are unticked, and ones that were unticked only
    /// for being saved are ticked again if their new number isn't.
    /// </summary>
    public IReadOnlyList<PlannedTitle> NumberEpisodesFrom(EpisodeNumber first)
    {
        var next = first.Episode;
        foreach (var title in Episodes)
        {
            var number = new EpisodeNumber(first.Season, next, title.Episode!.LastEpisode is null ? null : next + title.Episode.Count - 1);
            next += number.Count;
            var wasSaved = title.AlreadySaved;
            title.Episode = number;
            if (!title.Renamed)
                title.Name = GuideName(number) ?? OriginalName(title, number);
            if (wasSaved)
            {
                title.AlreadySaved = false;
                title.Ticked = true;
            }
        }

        var layout = Layout();
        var paths = Paths();
        var saved = Episodes.Where(t => t.Ticked && IsSaved(t, paths[t], layout)).ToList();
        foreach (var title in saved)
        {
            title.Ticked = false;
            title.AlreadySaved = true;
        }

        return saved;
    }

    /// <summary>The name the title came with (from TheDiscDB), while it keeps the number it came with.</summary>
    private static string OriginalName(PlannedTitle title, EpisodeNumber number) =>
        title.Match.Role == TitleRole.Episode && title.Match.Episode == number ? title.Match.Extra?.Title ?? "" : "";

    /// <summary>The guide's name for a title holding <paramref name="number"/>: "Part One &amp; Part Two" for two episodes.</summary>
    private string? GuideName(EpisodeNumber number)
    {
        if (Show is null)
            return null;

        var names = Enumerable.Range(number.Episode, number.Count)
            .Select(e => Show.NameOf(number.Season, e))
            .ToList();
        if (names.Any(n => n is null))
            return names[0] is { } firstName ? FileNamer.ToSafeName(firstName) : null;
        return FileNamer.ToSafeName(string.Join(" & ", names.Distinct()));
    }
}
