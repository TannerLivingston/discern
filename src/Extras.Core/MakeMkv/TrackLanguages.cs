using System.Globalization;
using System.Security;
using System.Text.RegularExpressions;

namespace Extras.Core.MakeMkv;

/// <summary>
/// Which audio and subtitle languages to keep, by ISO 639-2 code ("eng"; "fre" and "fra" match).
/// Null keeps every language, as MakeMKV does unless told otherwise; an empty list keeps none.
/// Tracks without a language are always kept.
/// </summary>
public sealed partial record TrackLanguages(IReadOnlyList<string>? Audio, IReadOnlyList<string>? Subtitles)
{
    public static readonly TrackLanguages All = new(null, null);

    /// <summary>The same languages for audio and subtitles; none (or null) keeps everything.</summary>
    public static TrackLanguages Preferred(IReadOnlyList<string>? languages) =>
        languages is null || languages.Count == 0 ? All : new(languages, languages);

    /// <summary>True when nothing is left out, so MakeMKV's own settings apply.</summary>
    public bool KeepsAll => Audio is null && Subtitles is null;

    /// <summary>
    /// The audio languages kept in <paramref name="title"/>, as the disc spells them, or null for
    /// all. If none of the chosen languages is there, all its audio is kept rather than leaving
    /// it silent.
    /// </summary>
    public IReadOnlyList<string>? AudioKeptIn(DiscTitle title)
    {
        if (Audio is null)
            return null;
        var kept = OnTitle(title, TrackKind.Audio, Audio);
        return kept.Count == 0 ? null : kept;
    }

    /// <summary>The subtitle languages kept in <paramref name="title"/>: null for all, empty for none.</summary>
    public IReadOnlyList<string>? SubtitlesKeptIn(DiscTitle title) =>
        Subtitles is null ? null : OnTitle(title, TrackKind.Subtitles, Subtitles);

    private static List<string> OnTitle(DiscTitle title, TrackKind kind, IReadOnlyList<string> chosen) => title.Tracks
        .Where(t => t.Kind == kind && !t.IsDerived && t.LanguageCode.Length > 0 && chosen.Any(c => LanguageCodes.Same(c, t.LanguageCode)))
        .Select(t => t.LanguageCode)
        .Distinct()
        .ToList();

    /// <summary>True when the track would be saved. Mirrors <see cref="SelectionRuleFor"/>, for estimates.</summary>
    public bool Keeps(DiscTitle title, DiscTrack track)
    {
        if (track.LanguageCode.Length == 0 || track.Kind == TrackKind.Video)
            return true;
        if (track.Kind == TrackKind.Audio)
        {
            var audio = AudioKeptIn(title);
            return audio is null || audio.Contains(track.LanguageCode)
                   || title.Tracks.Count(t => t.Kind == TrackKind.Audio && !t.IsDerived) == 1;
        }

        var subtitles = SubtitlesKeptIn(title);
        return subtitles is null || subtitles.Contains(track.LanguageCode);
    }

    /// <summary>
    /// Roughly how much smaller <paramref name="title"/> is without the left-out audio tracks.
    /// Only tracks with a stated bitrate count, so lossless tracks (no bitrate) and subtitles,
    /// which are small, are not included.
    /// </summary>
    public long BytesSaved(DiscTitle title) => title.Tracks
        .Where(t => t.Kind == TrackKind.Audio && !t.IsDerived && t.BitsPerSecond > 0 && !Keeps(title, t))
        .Sum(t => (long)(t.BitsPerSecond / 8.0 * title.Duration.TotalSeconds));

    /// <summary>True when a left-out audio track has no stated bitrate, so <see cref="BytesSaved"/> undercounts.</summary>
    public bool LeavesOutUnmeasuredAudio(DiscTitle title) =>
        title.Tracks.Any(t => t.Kind == TrackKind.Audio && !t.IsDerived && t.BitsPerSecond == 0 && !Keeps(title, t));

    /// <summary>
    /// MakeMKV's track selection rule for <paramref name="title"/>, or null to leave MakeMKV's own.
    /// Like MakeMKV's default rule, it drops 3D video and the duplicate audio tracks MakeMKV makes
    /// (a lossless track's core, a stereo mix where a surround one exists in the same language).
    /// Tracks keep the disc's order, which usually puts the original language first.
    /// </summary>
    public string? SelectionRuleFor(DiscTitle title)
    {
        if (KeepsAll)
            return null;

        var audio = AudioKeptIn(title)?.Where(IsLanguageCode).ToList();
        var subtitles = SubtitlesKeptIn(title)?.Where(IsLanguageCode).ToList();
        var rule = new List<string> { "-sel:all", "+sel:video" };
        // "single": a title's only audio track is kept whatever its language.
        rule.Add(audio is null ? "+sel:audio" : $"+sel:audio&(nolang|single|{string.Join('|', audio)})");
        if (subtitles is null)
            rule.Add("+sel:subtitle");
        else if (subtitles.Count > 0)
            rule.Add($"+sel:subtitle&({string.Join('|', subtitles)})");
        rule.AddRange(["-sel:(havemulti|havecore)", "-sel:mvcvideo"]);
        return string.Join(',', rule);
    }

    /// <summary>
    /// A MakeMKV profile using <paramref name="selectionRule"/>. The other settings are MakeMKV's
    /// defaults (its default.mmcp.xml): copy tracks as they are, raw or WAV LPCM for PCM audio,
    /// and the usual MKV flags.
    /// </summary>
    public static string Profile(string selectionRule)
    {
        var rule = SecurityElement.Escape(selectionRule);
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <!-- Written by Discern for one rip: MakeMKV's default settings, with its own choice of audio and subtitle languages. -->
            <profile>
                <name lang="eng">Discern</name>
                <mkvSettings ignoreForcedSubtitlesFlag="true" useISO639Type2T="false" setFirstAudioTrackAsDefault="true"
                    setFirstSubtitleTrackAsDefault="true" setFirstForcedSubtitleTrackAsDefault="true" insertFirstChapter00IfMissing="true" />
                <outputSettings name="copy" outputFormat="directCopy"><description lang="eng">Copy track as is</description></outputSettings>
                <outputSettings name="lpcm" outputFormat="LPCM-raw"><description lang="eng">Save as raw LPCM</description></outputSettings>
                <outputSettings name="wavex" outputFormat="LPCM-wavex"><description lang="eng">Save as LPCM in WAV container</description></outputSettings>
                <trackSettings input="default"><output outputSettingsName="copy" defaultSelection="{rule}" /></trackSettings>
                <trackSettings input="LPCM-stereo"><output outputSettingsName="lpcm" defaultSelection="{rule}" /></trackSettings>
                <trackSettings input="LPCM-multi"><output outputSettingsName="wavex" defaultSelection="{rule}" /></trackSettings>
            </profile>

            """;
    }

    // Anything else could break the rule's syntax.
    private static bool IsLanguageCode(string code) => LanguageCode().IsMatch(code);

    [GeneratedRegex("^[a-z]{3}$")]
    private static partial Regex LanguageCode();
}

/// <summary>A track's kind, from MakeMKV's SINFO type codes (6201 to 6203).</summary>
public enum TrackKind
{
    Video,
    Audio,
    Subtitles,
}

/// <summary>
/// One track of a title, from the scan's SINFO lines. <paramref name="BitsPerSecond"/> is 0 when
/// MakeMKV doesn't say (lossless audio, subtitles). <paramref name="Flags"/> are MakeMKV's stream
/// flags (makemkv-oss apdefs.h, AP_AVStreamFlag_*).
/// </summary>
public sealed record DiscTrack(TrackKind Kind, string LanguageCode, string LanguageName, string Description, long BitsPerSecond, int Flags)
{
    private const int DerivedStreamFlag = 2048;
    private const int ForcedSubtitlesFlag = 4096;

    /// <summary>
    /// A track MakeMKV makes from another one: the core of a lossless audio track, or a
    /// subtitle track's "forced only" lines. MakeMKV doesn't save these by default.
    /// </summary>
    public bool IsDerived => (Flags & DerivedStreamFlag) != 0;

    public bool IsForcedOnly => (Flags & ForcedSubtitlesFlag) != 0;

    /// <summary>"768 Kb/s" or "1.5 Mb/s" in bits per second; 0 if it can't be read.</summary>
    public static long ParseBitrate(string text)
    {
        var match = Regex.Match(text, @"^\s*([\d.]+)\s*([KMG]?)b/s", RegexOptions.IgnoreCase);
        if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return 0;
        var scale = match.Groups[2].Value.ToUpperInvariant() switch { "K" => 1e3, "M" => 1e6, "G" => 1e9, _ => 1 };
        return (long)(value * scale);
    }
}
