namespace Extras.Core.Output.MediaServers;

/// <summary>
/// Plex. From Plex's "Local Files for Movie Trailers and Extras" article: extras go in a subfolder
/// named "Behind The Scenes", "Deleted Scenes", "Featurettes", "Interviews", "Scenes", "Shorts",
/// "Trailers" or "Other" (file name suffixes such as "-featurette" also work, but folders are
/// used). Plex has no clips folder, so clips go in Scenes.
/// <para>
/// Several cuts on one disc are saved as versions, "&lt;folder&gt; - Extended Cut", which Plex
/// groups into one film (its naming article shows "Pulp Fiction (1994) - 1080p.mkv"). Plex's
/// editions ("{edition-Extended Cut}") are not used: they need Plex Pass, each edition must have
/// its own folder for extras to show (with several editions in one folder, none of them shows its
/// extras), and Discern only saves inside the one film folder.
/// </para>
/// </summary>
public sealed class PlexProfile : MediaServerProfile
{
    internal PlexProfile()
    {
    }

    public override MediaServer Server => MediaServer.Plex;

    public override string Name => "Plex";

    public override string CutsNote =>
        "Plex shows cuts of a film as versions of one film, labelled by picture quality rather than by these names.";

    public override IReadOnlyList<ExtraKind> Kinds { get; } =
    [
        ExtraKind.BehindTheScenes,
        ExtraKind.DeletedScenes,
        ExtraKind.Featurettes,
        ExtraKind.Interviews,
        ExtraKind.Scenes,
        ExtraKind.Shorts,
        ExtraKind.Trailers,
        ExtraKind.Other,
    ];

    public override string ExtrasFolder(ExtraKind kind) => kind switch
    {
        ExtraKind.BehindTheScenes => "Behind The Scenes",
        ExtraKind.DeletedScenes => "Deleted Scenes",
        ExtraKind.Featurettes => "Featurettes",
        ExtraKind.Interviews => "Interviews",
        ExtraKind.Scenes or ExtraKind.Clips => "Scenes",
        ExtraKind.Shorts => "Shorts",
        ExtraKind.Trailers => "Trailers",
        ExtraKind.Other => "Other",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// "ShowName (2001) - s01e01 - Optional_Info.ext", from Plex's "Naming and organizing your TV
    /// show files" article, whose example is "Band of Brothers (2001) - s01e01 - Currahee.mkv".
    /// Two episodes in one file are "s02e18-e19". Plex reads the notation in either case.
    /// </summary>
    public override string EpisodeName(string showFolderName, EpisodeNumber number, string? title) =>
        string.IsNullOrWhiteSpace(title)
            ? $"{showFolderName} - {EpisodeCode(number)}"
            : $"{showFolderName} - {EpisodeCode(number)} - {title}";

    // Plex's "Local Files for TV Show Trailers and Extras" article puts a show's extras folders in
    // the show's folder. Plex Web, the desktop app, Apple TV and Android TV don't show season
    // extras (the article's own table), so a TV disc's extras always go with the show.
}
