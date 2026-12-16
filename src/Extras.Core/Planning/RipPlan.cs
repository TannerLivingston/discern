using Extras.Core.Matching;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Planning;

/// <summary>How a ticked title is saved.</summary>
public enum PlannedRole
{
    /// <summary>"&lt;folder&gt;.mkv".</summary>
    Film,

    /// <summary>"&lt;folder&gt; - &lt;name&gt;.mkv": another cut, which media servers show as a version of the film.</summary>
    Version,

    /// <summary>"&lt;extras folder&gt;/&lt;name&gt;.mkv".</summary>
    Extra,

    /// <summary>"Season 01/&lt;show&gt; S01E03 &lt;name&gt;.mkv": an episode of a TV show (see <see cref="PlannedTitle.Episode"/>).</summary>
    Episode,
}

/// <summary>One disc title in the plan: whether to rip it, and what to call it.</summary>
public sealed class PlannedTitle
{
    internal PlannedTitle(TitleMatch match)
    {
        Match = match;
        switch (match.Role)
        {
            case TitleRole.Film:
                Role = PlannedRole.Film;
                Ticked = true;
                Name = match.Cut is { IsGeneric: false } cut ? cut.Label : "";
                break;
            case TitleRole.Version:
                Role = PlannedRole.Version;
                Ticked = true;
                Name = match.Cut!.Label;
                break;
            case TitleRole.Extra:
                Role = PlannedRole.Extra;
                Ticked = !match.Extra!.IsStartupTrailer;
                Name = match.Extra.Title;
                Kind = ExtraClassifier.Classify(match.Extra);
                break;
            case TitleRole.Episode:
                Role = PlannedRole.Episode;
                Ticked = true;
                Name = match.Extra?.Title ?? "";
                Episode = match.Episode;
                break;
            default:
                Role = PlannedRole.Extra;
                Ticked = false;
                Name = match.Extra?.Title ?? $"Title {match.Title.Index}";
                Kind = match.Extra is { } extra ? ExtraClassifier.Classify(extra) : ExtraKind.Other;
                break;
        }
    }

    public TitleMatch Match { get; }

    public DiscTitle Title => Match.Title;

    public bool Ticked { get; set; }

    public PlannedRole Role { get; internal set; }

    /// <summary>For an episode, which one it is.</summary>
    public EpisodeNumber? Episode { get; internal set; }

    /// <summary>An extra's file name, a version's label ("Extended Cut"), or an episode's title ("Pilot", or empty when unknown).</summary>
    public string Name { get; set; } = "";

    /// <summary>The kind of extra, which decides its folder (<see cref="MediaServerProfile.ExtrasFolder"/>).</summary>
    public ExtraKind Kind { get; set; } = ExtraKind.Other;

    /// <summary>True once the user has typed a name, so dvdcompare's lost letters no longer matter.</summary>
    public bool Renamed { get; set; }

    /// <summary>dvdcompare lost letters in this name (accents, curly apostrophes) and nobody has fixed it.</summary>
    public bool NameNeedsChecking => Role == PlannedRole.Extra && Match.Extra is { HasUnreadableCharacters: true } && !Renamed;

    /// <summary>Set when the planned file is already in the library, so it's left unticked.</summary>
    public bool AlreadySaved { get; internal set; }
}

/// <summary>
/// The titles on a disc, which to rip, and where each goes in the film's folder, laid out the
/// way the chosen media server expects (<see cref="MovieLayout"/>).
/// </summary>
public sealed partial class RipPlan
{
    private RipPlan(string movieFolder, IReadOnlyList<PlannedTitle> titles, MatchResult match, MediaServerProfile profile)
    {
        MovieFolder = movieFolder;
        Titles = titles;
        MatchResult = match;
        Profile = profile;
    }

    /// <param name="match">The disc's titles and what each one is.</param>
    /// <param name="movieFolder">The film's folder.</param>
    /// <param name="profile">The media server the library is for; Jellyfin if not given.</param>
    public static RipPlan Create(MatchResult match, string movieFolder, MediaServerProfile? profile = null) =>
        new(movieFolder, match.Titles.Select(m => new PlannedTitle(m)).ToList(), match, profile ?? MediaServerProfile.Jellyfin);

    public string MovieFolder { get; set; }

    /// <summary>The media server whose folder and file names are used.</summary>
    public MediaServerProfile Profile { get; }

    public IReadOnlyList<PlannedTitle> Titles { get; }

    public MatchResult MatchResult { get; }

    /// <summary>Which audio and subtitle languages to keep.</summary>
    public TrackLanguages Languages { get; set; } = TrackLanguages.All;

    /// <summary>
    /// True when the titles are files ripped earlier (e.g. with the MakeMKV app), to be moved and
    /// renamed into the library rather than ripped from a disc.
    /// </summary>
    public bool FromFiles { get; set; }

    /// <summary>Set when the user chose to replace a film already in the folder.</summary>
    public bool ReplaceExistingFilm { get; set; }

    public IEnumerable<PlannedTitle> Ticked => Titles.Where(t => t.Ticked);

    public long TickedBytes => Ticked.Sum(t => t.Title.SizeBytes);

    public PlannedTitle? Film => Titles.FirstOrDefault(t => t.Role == PlannedRole.Film);

    /// <summary>
    /// Where every title would be saved. Ticked titles get their names first (the film, then
    /// versions, then extras in disc order), so an unticked title never takes a ticked one's name.
    /// </summary>
    public IReadOnlyDictionary<PlannedTitle, string> Paths()
    {
        if (Show is not null)
            return EpisodePaths();

        var layout = new MovieLayout(MovieFolder, Profile);
        var paths = new Dictionary<PlannedTitle, string>();
        foreach (var title in Titles.OrderBy(t => !t.Ticked).ThenBy(t => t.Role).ThenBy(t => t.Title.Index))
        {
            paths[title] = title.Role switch
            {
                PlannedRole.Film => layout.MainFeature(string.IsNullOrWhiteSpace(title.Name) || !HasOtherVersions(title) ? null : title.Name),
                PlannedRole.Version => layout.MainFeature(string.IsNullOrWhiteSpace(title.Name) ? null : title.Name),
                _ => layout.Extra(title.Name, title.Kind),
            };
        }

        return paths;
    }

    /// <summary>The film's own name is plain unless other cuts sit beside it.</summary>
    private bool HasOtherVersions(PlannedTitle film) => Titles.Any(t => t != film && t.Ticked && t.Role == PlannedRole.Version);

    /// <summary>Makes <paramref name="title"/> the film. The previous film becomes an unticked extra.</summary>
    public void MakeFilm(PlannedTitle title)
    {
        foreach (var other in Titles.Where(t => t != title && t.Role == PlannedRole.Film))
        {
            other.Role = PlannedRole.Extra;
            other.Kind = ExtraKind.Other;
            other.Name = $"Title {other.Title.Index}";
            other.Ticked = false;
        }

        title.Role = PlannedRole.Film;
        title.Name = "";
        title.Ticked = true;
    }

    /// <summary>Makes <paramref name="title"/> another cut of the film, labelled e.g. "Extended Cut".</summary>
    public void MakeVersion(PlannedTitle title, string label)
    {
        title.Role = PlannedRole.Version;
        title.Name = label;
        title.Ticked = true;
    }

    /// <summary>Makes <paramref name="title"/> an extra of the given kind, which decides its folder.</summary>
    public void MakeExtra(PlannedTitle title, ExtraKind kind)
    {
        if (title.Role != PlannedRole.Extra && string.IsNullOrWhiteSpace(title.Name))
            title.Name = $"Title {title.Title.Index}";
        title.Role = PlannedRole.Extra;
        title.Kind = kind;
    }

    /// <summary>
    /// Unticks titles whose file is already in the library (e.g. the same disc ripped before, or a
    /// rip that stopped part way), the film included, and returns them. Ticking the film again
    /// leads to <see cref="FilmAlreadySaved"/>: keep both copies, or replace the old one.
    /// </summary>
    public IReadOnlyList<PlannedTitle> UntickAlreadySaved()
    {
        var paths = Paths();
        var layout = IsTv ? Layout() : null;
        var saved = Titles.Where(t => t.Ticked && IsSaved(t, paths[t], layout)).ToList();
        foreach (var title in saved)
        {
            title.Ticked = false;
            title.AlreadySaved = true;
        }

        return saved;
    }

    /// <summary>True when the film is ticked and a file already has its name.</summary>
    public bool FilmAlreadySaved => Film is { Ticked: true } film && File.Exists(Paths()[film]);

    /// <summary>
    /// Keeps the film already in the folder and saves this one beside it as a version,
    /// labelled by resolution ("1080p") when known.
    /// </summary>
    public void KeepBothFilms()
    {
        if (Film is not { } film)
            return;
        film.Role = PlannedRole.Version;
        film.Name = film.Title.Resolution ?? "Version 2";
    }
}
