namespace Extras.Core.Output.MediaServers;

/// <summary>
/// Emby. From Emby's movie naming guide (emby.media/support/articles/Movie-Naming.html): extras go
/// in one level of subfolder named "extras", "specials", "shorts", "scenes", "featurettes",
/// "behind the scenes", "deleted scenes", "interviews" or "trailers", and all of them show
/// together in the film's Extras row. Versions sit in the film's folder, named
/// "&lt;folder&gt; - label", and Emby shows the label. It has no clips or other folder: clips go
/// in scenes, and anything else in the plain extras folder.
/// </summary>
public sealed class EmbyProfile : MediaServerProfile
{
    internal EmbyProfile()
    {
    }

    public override MediaServer Server => MediaServer.Emby;

    public override string Name => "Emby";

    public override string CutsNote =>
        "Emby shows cuts of a film as versions you can pick between, e.g. \"Theatrical Cut\" and \"Extended Cut\".";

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
        ExtraKind.BehindTheScenes => "behind the scenes",
        ExtraKind.DeletedScenes => "deleted scenes",
        ExtraKind.Featurettes => "featurettes",
        ExtraKind.Interviews => "interviews",
        ExtraKind.Scenes or ExtraKind.Clips => "scenes",
        ExtraKind.Shorts => "shorts",
        ExtraKind.Trailers => "trailers",
        ExtraKind.Other => "extras",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// Emby's TV naming guide (emby.media/support/articles/TV-Naming.html) takes the same extras
    /// folders in a series folder ("Fawlty Towers/interviews") or a season folder
    /// ("Season 2/specials").
    /// </summary>
    public override bool SeasonExtras => true;
}
