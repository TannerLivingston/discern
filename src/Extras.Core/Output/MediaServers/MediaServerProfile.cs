namespace Extras.Core.Output.MediaServers;

/// <summary>The media servers Discern can lay a library out for.</summary>
public enum MediaServer
{
    Jellyfin,
    Emby,
    Plex,
    Kodi,
}

/// <summary>
/// How one media server expects a library to be named and arranged. Everything that differs
/// from one server to another is asked of the profile; ripping, naming the titles, the checklist
/// and <see cref="LibraryWriter"/>'s rules are the same for all of them.
/// <para>
/// Films are laid out by <see cref="MovieLayout"/>, which asks the film and extras rules below.
/// TV shows are laid out by <see cref="EpisodeLayout"/>, which asks the TV rules (a season's
/// folder, an episode's file name such as "Show (2020) S01E01", whether a season can hold extras)
/// and reuses the extras rules for a show's or a season's extras.
/// </para>
/// The rules, and where each was found, are written down in docs/media-servers.md.
/// </summary>
public abstract class MediaServerProfile
{
    public static MediaServerProfile Jellyfin { get; } = new JellyfinProfile();

    public static MediaServerProfile Emby { get; } = new EmbyProfile();

    public static MediaServerProfile Plex { get; } = new PlexProfile();

    public static MediaServerProfile Kodi { get; } = new KodiProfile();

    /// <summary>Every profile, in the order a menu lists them.</summary>
    public static IReadOnlyList<MediaServerProfile> All { get; } = [Jellyfin, Emby, Plex, Kodi];

    public static MediaServerProfile For(MediaServer server) => server switch
    {
        MediaServer.Jellyfin => Jellyfin,
        MediaServer.Emby => Emby,
        MediaServer.Plex => Plex,
        MediaServer.Kodi => Kodi,
        _ => throw new ArgumentOutOfRangeException(nameof(server), server, null),
    };

    public abstract MediaServer Server { get; }

    /// <summary>The server's name, for messages: "Jellyfin".</summary>
    public abstract string Name { get; }

    public override string ToString() => Name;

    // ---- Films ----

    /// <summary>
    /// The film's file name, without the extension. Every supported server wants it named exactly
    /// like its "Title (Year)" folder.
    /// </summary>
    public virtual string FilmName(string folderName) => folderName;

    /// <summary>
    /// The file name, without the extension, for another cut or copy of the film saved beside it:
    /// "The Northman (2022) - Extended Cut". Every supported server groups files named
    /// "&lt;folder&gt; - anything" with the film as versions of it.
    /// </summary>
    public virtual string VersionName(string folderName, string label) => $"{folderName} - {label}";

    /// <summary>One plain sentence about how this server shows several cuts of a film.</summary>
    public abstract string CutsNote { get; }

    /// <summary>
    /// A few words about how this server shows two copies of the film kept side by side, for
    /// "Keep both: … (Jellyfin shows them as versions)".
    /// </summary>
    public virtual string KeepBothNote => $"{Name} shows them as versions";

    // ---- Extras ----

    /// <summary>
    /// The kinds of extra that have a folder of their own on this server, in the order a menu
    /// lists them. Any other kind is filed with the nearest of these (see <see cref="ExtrasFolder"/>).
    /// Empty when every extra goes in one folder.
    /// </summary>
    public abstract IReadOnlyList<ExtraKind> Kinds { get; }

    /// <summary>
    /// The folder, inside the film's folder, for an extra of <paramref name="kind"/>, e.g.
    /// "deleted scenes". A kind the server has no folder for gets the nearest folder it has.
    /// </summary>
    public abstract string ExtrasFolder(ExtraKind kind);

    /// <summary>
    /// Where an extra named <paramref name="name"/> goes, relative to the film's folder and
    /// without the extension: "featurettes/An Ageless Epic". A server that marked extras with a
    /// file name suffix instead of a folder would override this.
    /// </summary>
    public virtual string ExtraPath(string name, ExtraKind kind) => Path.Combine(ExtrasFolder(kind), name);

    // ---- TV shows ----
    // A show is laid out by EpisodeLayout: "Show (Year)/Season 01/<episode>.mkv", with the disc's
    // extras in the same extras folders as a film's, inside the show's folder or a season's.

    /// <summary>
    /// A season's folder, inside the show's: "Season 01". Season 0 holds specials ("Season 00"),
    /// which every supported server reads as specials.
    /// </summary>
    public virtual string SeasonFolder(int season) => $"Season {season:00}";

    /// <summary>"S01E03", or "S01E03-E04" for one file holding two episodes.</summary>
    public virtual string EpisodeCode(EpisodeNumber number) => number.Code;

    /// <summary>
    /// An episode's file name, without the extension: "Show (2005) S01E03 Pilot", or
    /// "Show (2005) S01E03" when the episode's title isn't known.
    /// </summary>
    public virtual string EpisodeName(string showFolderName, EpisodeNumber number, string? title) =>
        string.IsNullOrWhiteSpace(title)
            ? $"{showFolderName} {EpisodeCode(number)}"
            : $"{showFolderName} {EpisodeCode(number)} {title}";

    /// <summary>
    /// Whether a season's folder can hold extras of its own, shown with that season. When a TV
    /// disc's episodes all belong to one season, its extras go there; otherwise, and on servers
    /// without season extras, they go in the show's folder.
    /// </summary>
    public virtual bool SeasonExtras => false;

    /// <summary>One plain sentence about a TV show's extras on this server, when there's something to know.</summary>
    public virtual string? TvExtrasNote => null;
}
