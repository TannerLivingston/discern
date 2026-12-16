using Extras.Core.DvdCompare;

namespace Extras.Core.TheDiscDb;

/// <summary>
/// A disc as TheDiscDB records it: the film and release it belongs to, and what each of its
/// titles is.
/// </summary>
/// <param name="Film">The film's name and year, e.g. "E.T. the Extra-Terrestrial (1982)".</param>
/// <param name="MediaType">TheDiscDB's type for the film's entry: "Movie" or "Series".</param>
/// <param name="Release">The release the disc comes from, e.g. "2022 4K".</param>
/// <param name="DiscNumber">The disc's place in that release, from 1.</param>
/// <param name="DiscName">The disc's name in that release, e.g. "4K" or "Bonus Disc".</param>
/// <param name="Format">"DVD", "Blu-ray" or "UHD".</param>
/// <param name="ContentHash">The fingerprint the disc was found by.</param>
/// <param name="Titles">Every title on the disc, named or not, as MakeMKV listed them for whoever added it.</param>
public sealed record KnownDisc(
    FilmTitle Film,
    string MediaType,
    string Release,
    int DiscNumber,
    string DiscName,
    string Format,
    string ContentHash,
    IReadOnlyList<KnownTitle> Titles)
{
    public bool IsSeries => MediaType.Equals("Series", StringComparison.OrdinalIgnoreCase);

    /// <summary>"2022 4K release, disc 2 (4K)".</summary>
    public string Describe =>
        $"{(Release.Length > 0 ? $"{Release} release, " : "")}disc {DiscNumber}{(DiscName.Length > 0 ? $" ({DiscName})" : "")}";
}

/// <summary>One title of a disc on TheDiscDB.</summary>
/// <param name="Index">MakeMKV's title number for whoever added the disc. Not comparable with this scan's, which skips short titles.</param>
/// <param name="SourceFile">The playlist or stream it plays, e.g. "00800.mpls": the same on every copy of the disc.</param>
/// <param name="SegmentMap">The stream files it's made of, e.g. "138,140". MakeMKV ends long maps with "...".</param>
/// <param name="ItemType">"MainMovie", "Extra", "DeletedScene", "Trailer", "Episode", one of the newer kinds (see <see cref="KnownTitle.Types"/>), or empty when nobody has said what it is.</param>
/// <param name="Name">The title's name, e.g. "The E.T. Reunion"; empty for unnamed titles.</param>
public sealed record KnownTitle(
    int Index,
    string SourceFile,
    string SegmentMap,
    TimeSpan Duration,
    long SizeBytes,
    string ItemType,
    string Name,
    string? Season,
    string? Episode)
{
    public const string MainMovieType = "MainMovie";
    public const string ExtraType = "Extra";
    public const string DeletedSceneType = "DeletedScene";
    public const string TrailerType = "Trailer";
    public const string EpisodeType = "Episode";
    public const string FeaturetteType = "Featurette";
    public const string InterviewType = "Interview";
    public const string SceneType = "Scene";
    public const string MusicType = "Music";
    public const string ShortType = "Short";
    public const string OtherType = "Other";

    /// <summary>
    /// Every type TheDiscDB's "Identify" menu offers, with the words it shows for each, in its
    /// order (from TheDiscDB's IdentifyDiscItems page, December 2026).
    /// </summary>
    public static IReadOnlyList<(string Type, string Label)> Types { get; } =
    [
        (MainMovieType, "Main Movie"),
        (EpisodeType, "Episode"),
        (ExtraType, "Extra"),
        (DeletedSceneType, "Deleted Scene"),
        (TrailerType, "Trailer"),
        (FeaturetteType, "Featurette"),
        (InterviewType, "Interview"),
        (SceneType, "Scene"),
        (MusicType, "Music"),
        (ShortType, "Short"),
        (OtherType, "Other"),
    ];

    /// <summary>"Deleted Scene" for "DeletedScene": what TheDiscDB's site calls a type.</summary>
    public static string LabelFor(string type) =>
        Types.FirstOrDefault(t => t.Type.Equals(type, StringComparison.OrdinalIgnoreCase)).Label ?? type;

    /// <summary>Somebody has said what this title is.</summary>
    public bool IsNamed => ItemType.Length > 0;

    public bool IsMainMovie => ItemType.Equals(MainMovieType, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A TheDiscDB lookup failed, with a message fit to show the user.</summary>
public sealed class TheDiscDbException(string message, Exception? inner = null) : Exception(message, inner);
