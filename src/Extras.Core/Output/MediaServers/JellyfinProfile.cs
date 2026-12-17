namespace Extras.Core.Output.MediaServers;

/// <summary>
/// Jellyfin. Extras folder names are the ones Jellyfin's own naming rules recognise
/// (Emby.Naming/Common/NamingOptions.cs, VideoExtraRules), and files named
/// "&lt;folder&gt; - anything" beside the film are grouped with it as versions
/// (Emby.Naming/Video/VideoListResolver.cs). Every kind of extra has its own folder.
/// </summary>
public sealed class JellyfinProfile : MediaServerProfile
{
    internal JellyfinProfile()
    {
    }

    public override MediaServer Server => MediaServer.Jellyfin;

    public override string Name => "Jellyfin";

    public override string CutsNote =>
        "Jellyfin shows cuts of a film as versions you can pick between, e.g. \"Theatrical Cut\" and \"Extended Cut\".";

    public override IReadOnlyList<ExtraKind> Kinds { get; } = Enum.GetValues<ExtraKind>();

    public override string ExtrasFolder(ExtraKind kind) => kind switch
    {
        ExtraKind.BehindTheScenes => "behind the scenes",
        ExtraKind.DeletedScenes => "deleted scenes",
        ExtraKind.Featurettes => "featurettes",
        ExtraKind.Interviews => "interviews",
        ExtraKind.Scenes => "scenes",
        ExtraKind.Shorts => "shorts",
        ExtraKind.Trailers => "trailers",
        ExtraKind.Clips => "clips",
        ExtraKind.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// Jellyfin's TV guide lists the same extras folders "in a series or season folder"
    /// (jellyfin.org/docs/general/server/media/shows), with season examples such as
    /// "Season 1/trailers".
    /// </summary>
    public override bool SeasonExtras => true;
}
