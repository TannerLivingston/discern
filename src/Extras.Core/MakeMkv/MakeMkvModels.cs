using System.Text.RegularExpressions;

namespace Extras.Core.MakeMkv;

/// <summary>A drive's state, as MakeMKV reports it (makemkv-oss apdefs.h, AP_DriveState).</summary>
public enum DriveState
{
    Empty,
    TrayOpen,
    DiscInserted,
    Loading,
    Unknown,
}

/// <summary>An optical drive from <c>DRV:</c> lines, e.g. disc:0 with "THE_NORTHMAN" inserted.</summary>
public sealed record OpticalDrive(int Index, DriveState State, string DriveName, string DiscName, string DevicePath)
{
    public bool HasDisc => State == DriveState.DiscInserted;

    /// <summary>A short name for the drive: "HL-DT-ST BD-RE BU40N" from "BD-RE HL-DT-ST BD-RE BU40N 1.03 SERIAL12345".</summary>
    public string ShortName
    {
        get
        {
            var words = DriveName.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (words.Count > 3 && words[0] is "BD-RE" or "BD-ROM" or "DVD-RW" or "DVD-ROM" or "DVD+-RW" or "DVD-R")
                words.RemoveAt(0);
            // Drop the firmware version and serial at the end.
            while (words.Count > 2 && (Regex.IsMatch(words[^1], @"^\d+\.\d+") || Regex.IsMatch(words[^1], @"\d") && words[^1].Length >= 8))
                words.RemoveAt(words.Count - 1);
            return words.Count == 0 ? $"Drive {Index}" : string.Join(' ', words);
        }
    }
}

/// <summary>What <c>makemkvcon info</c> found on a disc.</summary>
public sealed record DiscInfo(string Name, string VolumeLabel, string Type, IReadOnlyList<DiscTitle> Titles)
{
    public bool IsBluRay => Type.Contains("Blu-ray", StringComparison.OrdinalIgnoreCase);
}

/// <summary>One title MakeMKV can rip. <see cref="Index"/> is what <c>mkv</c> takes.</summary>
/// <param name="Segments">MakeMKV's segment map, e.g. "1-3,5" (TINFO 26). Play-all titles reuse other titles' segments.</param>
/// <param name="VideoSize">The video stream's size, e.g. "1920x1080" (SINFO 19).</param>
/// <param name="Tracks">Its video, audio and subtitle tracks, in disc order (SINFO lines).</param>
public sealed record DiscTitle(
    int Index,
    TimeSpan Duration,
    int Chapters,
    long SizeBytes,
    string SourceFile,
    string Segments,
    string OutputFileName,
    string? VideoSize,
    IReadOnlyList<DiscTrack>? Tracks = null)
{
    public IReadOnlyList<DiscTrack> Tracks { get; init; } = Tracks ?? [];

    /// <summary>"2160p", "1080p", "576p" and so on, from the video size, or null if unknown.</summary>
    public string? Resolution
    {
        get
        {
            var match = Regex.Match(VideoSize ?? "", @"^\d+x(\d+)$");
            return match.Success ? $"{match.Groups[1].Value}p" : null;
        }
    }

    /// <summary>The segment numbers in <see cref="Segments"/>: "1-3,5" gives 1, 2, 3, 5.</summary>
    public IReadOnlySet<int> SegmentNumbers => ParseSegments(Segments);

    /// <summary>
    /// Reads a segment map such as "1-3,5" or "487,488,489". MakeMKV cuts long maps short with
    /// "...", so a map ending that way is incomplete.
    /// </summary>
    public static IReadOnlySet<int> ParseSegments(string segments)
    {
        var numbers = new HashSet<int>();
        foreach (var part in segments.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var range = part.Split('-', StringSplitOptions.TrimEntries);
            if (range.Length == 1 && int.TryParse(range[0], out var single))
                numbers.Add(single);
            else if (range.Length == 2 && int.TryParse(range[0], out var from) && int.TryParse(range[1], out var to) && to >= from && to - from < 10_000)
                for (var n = from; n <= to; n++)
                    numbers.Add(n);
        }

        return numbers;
    }
}

/// <summary>A <c>MSG:</c> line: MakeMKV's own message, e.g. 5010 "Failed to open disc".</summary>
public sealed record MakeMkvMessage(int Code, string Text, IReadOnlyList<string> Parameters);

/// <summary>
/// Rip progress. <see cref="Fraction"/> runs from 0 to 1 over the copy itself, and never goes
/// back. Before the copy starts, while MakeMKV finds the drive and reads the disc's structure
/// again (about a minute for a 4K disc), <see cref="Copying"/> is false and the fraction is 0.
/// <see cref="Stage"/> is MakeMKV's name for what it's doing.
/// </summary>
public sealed record RipProgress(double Fraction, string? Stage, bool Copying);

/// <summary>How a <c>makemkvcon mkv</c> run ended, by MakeMKV's own account.</summary>
/// <summary>
/// One title's rip. <see cref="DriveMissing"/>: MakeMKV couldn't see the drive at all, even after
/// waiting for it to come back.
/// </summary>
public sealed record RipRunResult(
    int TitlesSaved, int TitlesFailed, IReadOnlyList<MakeMkvMessage> Messages, IReadOnlyList<string> Output, bool DriveMissing = false)
{
    public bool Succeeded => TitlesSaved >= 1 && TitlesFailed == 0;
}

/// <summary>The disc as scanned, plus makemkvcon's raw output (kept for troubleshooting).</summary>
public sealed record DiscScan(DiscInfo Disc, IReadOnlyList<MakeMkvMessage> Messages, IReadOnlyList<string> Output);

/// <summary>makemkvcon failed or couldn't run, with a message fit to show the user.</summary>
public sealed class MakeMkvException(string message, IReadOnlyList<string>? output = null, Exception? inner = null)
    : Exception(message, inner)
{
    public IReadOnlyList<string> Output { get; } = output ?? [];
}
