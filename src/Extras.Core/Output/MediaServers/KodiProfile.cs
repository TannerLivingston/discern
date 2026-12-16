namespace Extras.Core.Output.MediaServers;

/// <summary>
/// Kodi. Kodi 21 (Omega) and later add every video in a folder named "Extras" (any capitalisation)
/// beside the film as one of its extras, named after the file (xbmc/xbmc: CFileItem::IsVideoExtras
/// and CVideoInfoScanner::AddVideoExtras on the Omega branch). Kodi has no kinds of extra, and a
/// subfolder inside Extras would show up in the extra's name ("Deleted Scenes/Hel's Gate Open"), so
/// every extra goes straight in Extras. Kodi 20 and older don't show local extras at all.
/// <para>
/// Kodi keeps versions in its library rather than in file names: when it scans a second file of a
/// film it already has, it asks whether to keep it as a version. So cuts are saved beside the film
/// as "&lt;folder&gt; - Extended Cut", like the other servers.
/// </para>
/// </summary>
public sealed class KodiProfile : MediaServerProfile
{
    /// <summary>The one folder Kodi looks in for a film's extras.</summary>
    public const string ExtrasFolderName = "Extras";

    internal KodiProfile()
    {
    }

    public override MediaServer Server => MediaServer.Kodi;

    public override string Name => "Kodi";

    public override string CutsNote =>
        "When Kodi next scans your library, it asks whether to keep each cut as a version of the film.";

    public override string KeepBothNote => "Kodi can keep them as versions";

    public override IReadOnlyList<ExtraKind> Kinds { get; } = [];

    public override string ExtrasFolder(ExtraKind kind) => Enum.IsDefined(kind)
        ? ExtrasFolderName
        : throw new ArgumentOutOfRangeException(nameof(kind), kind, null);

    /// <summary>
    /// Kodi's wiki gives several episodes in one file as "S01E01E02"; its scanner reads each "E"
    /// number after the first (m_tvshowMultiPartEnumRegExp in xbmc/settings/AdvancedSettings.cpp).
    /// </summary>
    public override string EpisodeCode(EpisodeNumber number) => number.LastEpisode is { } last
        ? $"S{number.Season:00}" + string.Concat(Enumerable.Range(number.Episode, last - number.Episode + 1).Select(e => $"E{e:00}"))
        : number.Code;

    /// <summary>
    /// Kodi only adds local extras to films (CVideoInfoScanner::AddVideoExtras looks up a movie),
    /// so a TV show's are kept in its Extras folder without showing in Kodi.
    /// </summary>
    public override string TvExtrasNote =>
        "Kodi doesn't show a TV show's extras. They're kept in the show's Extras folder, where other apps can play them.";
}
