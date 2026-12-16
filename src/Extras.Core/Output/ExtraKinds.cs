using Extras.Core.Matching;
using System.Text.RegularExpressions;

namespace Extras.Core.Output;

/// <summary>
/// Kinds of extra. Every media server files these a little differently: each
/// <see cref="MediaServers.MediaServerProfile"/> says which folder each kind goes in, and where a
/// kind it has no folder for goes instead.
/// </summary>
public enum ExtraKind
{
    BehindTheScenes,
    DeletedScenes,
    Featurettes,
    Interviews,
    Scenes,
    Shorts,
    Trailers,
    Clips,
    Other,
}

/// <summary>
/// Suggests what kind of extra each title is, from its name. The same for every media server:
/// the server's profile then decides which folder that kind goes in.
/// </summary>
public static partial class ExtraClassifier
{
    [GeneratedRegex(@"\bdeleted\b|\bextended scenes?\b|\balternate (?:scenes?|endings?|openings?)\b|\bunused (?:scenes?|footage)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DeletedScenes();

    [GeneratedRegex(@"\btrailers?\b|\bteasers?\b|\b(?:tv|radio) spots?\b", RegexOptions.IgnoreCase)]
    private static partial Regex Trailers();

    [GeneratedRegex(@"\binterviews?\b|\bin conversation\b|\bconversations? with\b|\bq\s?&\s?a\b|\bpress conference\b", RegexOptions.IgnoreCase)]
    private static partial Regex Interviews();

    [GeneratedRegex(@"\bbehind[- ]the[- ]scenes\b|\bmaking[- ]of\b|^making\b|\bthe making\b|\bon (?:the )?set\b|\b(?:production|video) diar(?:y|ies)\b|\bb-roll\b|\bgag reels?\b|\bbloopers?\b|\bouttakes?\b", RegexOptions.IgnoreCase)]
    private static partial Regex BehindTheScenes();

    [GeneratedRegex(@"\bshort films?\b|\banimated shorts?\b", RegexOptions.IgnoreCase)]
    private static partial Regex Shorts();

    [GeneratedRegex(@"\bclips?\b", RegexOptions.IgnoreCase)]
    private static partial Regex Clips();

    // Checked in this order; the first match wins ("Deleted Scenes Trailer" is a deleted scene).
    private static readonly (ExtraKind Kind, Regex Pattern)[] Rules =
    [
        (ExtraKind.DeletedScenes, DeletedScenes()),
        (ExtraKind.Trailers, Trailers()),
        (ExtraKind.Interviews, Interviews()),
        (ExtraKind.BehindTheScenes, BehindTheScenes()),
        (ExtraKind.Shorts, Shorts()),
        (ExtraKind.Clips, Clips()),
    ];

    /// <summary>
    /// Uses the kind the source gave, if any. Otherwise suggests one from the extra's own title, then the extra it's nested under (so each
    /// deleted scene follows its "Deleted Scenes" heading), then its section heading.
    /// Anything unrecognised is a featurette, the most common kind of disc extra.
    /// </summary>
    public static ExtraKind Classify(ListedExtra extra)
    {
        // Start-up trailers advertise other films, so they aren't this film's trailers.
        if (extra.IsStartupTrailer)
            return ExtraKind.Other;

        // The source said what it is (TheDiscDB marks deleted scenes, trailers, interviews and so on).
        if (extra.Kind is { } known)
            return known;

        return Match(extra.RawTitle) ?? Match(extra.ParentTitle) ?? Match(extra.Section) ?? ExtraKind.Featurettes;
    }

    private static ExtraKind? Match(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        foreach (var (kind, pattern) in Rules)
        {
            if (pattern.IsMatch(text))
                return kind;
        }

        return null;
    }
}
