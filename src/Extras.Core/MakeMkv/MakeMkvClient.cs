using System.Text.RegularExpressions;

namespace Extras.Core.MakeMkv;

/// <summary>
/// The three makemkvcon commands the app uses: list drives, scan a disc, rip one title.
/// Titles are numbered by MakeMKV after leaving out titles shorter than the minimum length, so
/// the scan and every rip must use the same <see cref="MinLengthSeconds"/>.
/// </summary>
public sealed partial class MakeMkvClient(IMakeMkvRunner runner, int minLengthSeconds = MakeMkvClient.DefaultMinLengthSeconds)
{
    /// <summary>
    /// Short enough to keep brief extras (start-up trailers run about 30 seconds), long enough to
    /// drop most menu and logo clips. MakeMKV's own default, 120 seconds, would hide many extras.
    /// </summary>
    public const int DefaultMinLengthSeconds = 10;

    // makemkv-oss apdefs.h, AP_ItemAttributeId
    private const int TypeAttribute = 1;
    private const int ChapterCountAttribute = 8;
    private const int DurationAttribute = 9;
    private const int SizeBytesAttribute = 11;
    private const int SourceFileAttribute = 16;
    private const int SegmentsMapAttribute = 26;
    private const int OutputFileAttribute = 27;
    private const int VideoSizeAttribute = 19;
    private const int VideoFrameRateAttribute = 21;
    private const int NameAttribute = 2;
    private const int VolumeNameAttribute = 32;
    private const int LanguageCodeAttribute = 3;
    private const int LanguageNameAttribute = 4;
    private const int BitrateAttribute = 13;
    private const int StreamFlagsAttribute = 22;
    private const int TreeInfoAttribute = 30;

    public int MinLengthSeconds { get; } = minLengthSeconds;

    /// <summary>
    /// On a Mac, the drive sometimes drops out of MakeMKV's sight for up to about 40 seconds,
    /// often just as one rip ends and the next starts (seen with a BU40N on macOS 27). A rip that
    /// can't find the drive waits this long for it to come back, then tries again.
    /// </summary>
    public static readonly TimeSpan DriveWaitLimit = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan DriveCheckInterval = TimeSpan.FromSeconds(3);
    private const int RipAttempts = 3;

    /// <summary>What <see cref="RipProgress.Stage"/> says while a rip waits for the drive to come back.</summary>
    public const string WaitingForDriveStage = "Waiting for the drive";

    /// <summary>How to wait between drive checks. Tests replace it so they don't really wait.</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    /// <summary>Where the profile for a track selection rule is written before a rip.</summary>
    public string ProfileFolder { get; init; } = Path.Combine(Path.GetTempPath(), "Discern");

    /// <summary>The profile file a rip with a track selection rule uses.</summary>
    public string ProfilePath => Path.Combine(ProfileFolder, "track-languages.mmcp.xml");

    /// <summary>Optical drives that exist (not MakeMKV's empty slots).</summary>
    public async Task<IReadOnlyList<OpticalDrive>> GetDrivesAsync(CancellationToken cancellationToken)
    {
        var output = new List<string>();
        await runner.RunAsync(["-r", "info", "disc:9999"], output.Add, cancellationToken);

        var drives = new List<OpticalDrive>();
        foreach (var line in output.Select(RobotLineParser.Parse).OfType<RobotLine>().Where(l => l.Kind == "DRV"))
        {
            var state = line.Int(1) switch
            {
                0 => DriveState.Empty,
                1 => DriveState.TrayOpen,
                2 => DriveState.DiscInserted,
                3 => DriveState.Loading,
                256 => (DriveState?)null,
                _ => DriveState.Unknown,
            };
            if (state is not null && line.Text(4).Length > 0)
                drives.Add(new OpticalDrive(line.Int(0), state.Value, line.Text(4), line.Text(5), line.Text(6)));
        }

        // With no drive, MakeMKV also says "Failed to open disc"; only an expired or outdated
        // MakeMKV is worth reporting here.
        if (drives.Count == 0 && Messages(output).FirstOrDefault(m => OutdatedWords().IsMatch(m.Text)) is { } outdated)
            throw new MakeMkvException(Explain(outdated), output);

        return drives;
    }

    /// <summary>Reads the disc's titles. Takes from a few seconds (DVD) to a minute or two (Blu-ray).</summary>
    public async Task<DiscScan> ScanAsync(int driveIndex, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var output = new List<string>();
        var titles = new Dictionary<int, TitleBuilder>();
        string name = "", label = "", type = "";
        var sawTitleCount = false;

        await runner.RunAsync(
            ["-r", "--progress=-same", $"--minlength={MinLengthSeconds}", "info", $"disc:{driveIndex}"],
            raw =>
            {
                output.Add(raw);
                var line = RobotLineParser.Parse(raw);
                switch (line?.Kind)
                {
                    case "PRGV":
                        progress?.Report(Fraction(line));
                        break;
                    case "TCOUNT":
                        sawTitleCount = true;
                        break;
                    case "CINFO":
                        switch (line.Int(0))
                        {
                            case NameAttribute: name = line.Text(2); break;
                            case VolumeNameAttribute: label = line.Text(2); break;
                            case TypeAttribute: type = line.Text(2); break;
                        }
                        break;
                    case "TINFO":
                        Title(line.Int(0)).Set(line.Int(1), line.Text(3));
                        break;
                    case "SINFO":
                        if (line.Int(2) == VideoSizeAttribute)
                            Title(line.Int(0)).VideoSize ??= line.Text(4);
                        if (line.Int(2) == VideoFrameRateAttribute)
                            Title(line.Int(0)).FrameRate ??= DiscTitle.ParseFrameRate(line.Text(4));
                        Title(line.Int(0)).SetTrack(line.Int(1), line.Int(2), line.Int(3), line.Text(4));
                        break;
                }
            },
            cancellationToken);

        var messages = Messages(output);
        if (!sawTitleCount || titles.Count == 0)
        {
            var problem = messages.FirstOrDefault(IsProblem);
            throw new MakeMkvException(
                problem is not null ? Explain(problem) : "MakeMKV didn't find any titles on this disc.", output);
        }

        var discTitles = titles.Values.Where(t => t.Index >= 0).OrderBy(t => t.Index).Select(t => t.Build()).ToList();
        return new DiscScan(new DiscInfo(name, label, type, discTitles), messages, output);

        TitleBuilder Title(int index) =>
            titles.TryGetValue(index, out var builder) ? builder : titles[index] = new TitleBuilder(index);
    }

    /// <summary>
    /// Rips one title into <paramref name="folder"/>, which should be empty. MakeMKV runs this as
    /// separate tasks (finding the drive, reading the disc's structure again, then saving the
    /// title), and its progress starts again at 0 for each. Only the save is reported as
    /// progress, so it doesn't race to 100% while the disc is read and then start over.
    /// </summary>
    /// <param name="selectionRule">
    /// A MakeMKV track selection rule (see <see cref="TrackLanguages.SelectionRuleFor"/>), passed
    /// in a profile file; null leaves MakeMKV's own choice of tracks.
    /// </param>
    public async Task<RipRunResult> RipTitleAsync(
        int driveIndex, int titleIndex, string folder, IProgress<RipProgress>? progress, CancellationToken cancellationToken,
        string? selectionRule = null)
    {
        // Every attempt's output goes in one list, so the saved log shows the whole story.
        var output = new List<string>();
        string[] profile = [];
        if (selectionRule is not null)
        {
            Directory.CreateDirectory(ProfileFolder);
            await File.WriteAllTextAsync(ProfilePath, TrackLanguages.Profile(selectionRule), cancellationToken);
            profile = [$"--profile={ProfilePath}"];
            output.Add($"# Discern: track selection rule {selectionRule}");
        }

        for (var attempt = 1; ; attempt++)
        {
            var result = await RipOnceAsync(driveIndex, titleIndex, folder, profile, output, progress, cancellationToken);
            if (!result.DriveMissing)
                return result;

            progress?.Report(new RipProgress(0, WaitingForDriveStage, false));
            if (attempt == RipAttempts || !await WaitForDiscAsync(driveIndex, output, cancellationToken))
                return result;
        }
    }

    /// <summary>
    /// Checks the drive list until <paramref name="driveIndex"/> shows a disc again. False if
    /// <see cref="DriveWaitLimit"/> passes, or the drive comes back without a disc.
    /// </summary>
    private async Task<bool> WaitForDiscAsync(int driveIndex, List<string> output, CancellationToken cancellationToken)
    {
        for (var waited = TimeSpan.Zero; waited < DriveWaitLimit; waited += DriveCheckInterval)
        {
            await Delay(DriveCheckInterval, cancellationToken);
            var drive = (await GetDrivesAsync(cancellationToken)).FirstOrDefault(d => d.Index == driveIndex);
            if (drive is not null && drive.State != DriveState.Loading)
            {
                output.Add($"# Discern: drive {driveIndex} is back after about {(waited + DriveCheckInterval).TotalSeconds:0} s ({drive.State}).");
                return drive.HasDisc;
            }
        }

        output.Add($"# Discern: drive {driveIndex} didn't come back within {DriveWaitLimit.TotalMinutes:0} minutes.");
        return false;
    }

    private async Task<RipRunResult> RipOnceAsync(
        int driveIndex, int titleIndex, string folder, string[] profile, List<string> output, IProgress<RipProgress>? progress,
        CancellationToken cancellationToken)
    {
        var start = output.Count;
        var driveSeen = false;
        var driveListed = false;
        string? stage = null;
        var copying = false;
        var copied = 0.0;

        await runner.RunAsync(
            ["-r", "--progress=-same", $"--minlength={MinLengthSeconds}", .. profile, "mkv", $"disc:{driveIndex}", titleIndex.ToString(), folder],
            raw =>
            {
                output.Add(raw);
                var line = RobotLineParser.Parse(raw);
                switch (line?.Kind)
                {
                    case "DRV":
                        driveListed = true;
                        driveSeen |= line.Int(0) == driveIndex && line.Int(1) != NoDriveState && line.Text(4).Length > 0;
                        break;
                    case "PRGT":
                        stage = line.Text(2);
                        copying |= line.Int(0) == SaveTitlesTaskCode
                                    || stage.StartsWith("Saving", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "PRGC":
                        copying |= line.Int(0) == SaveTitleStepCode;
                        break;
                    case "PRGV":
                        if (copying)
                            copied = Math.Max(copied, Fraction(line));
                        progress?.Report(new RipProgress(copied, stage, copying));
                        break;
                }
            },
            cancellationToken);

        var messages = Messages(output.Skip(start));
        int saved = 0, failed = 0;
        if (messages.LastOrDefault(m => m.Code is CopyCompleteCode or CopyCompleteWithFailuresCode) is { } complete)
        {
            saved = ParameterInt(complete, 0);
            failed = complete.Code == CopyCompleteWithFailuresCode ? ParameterInt(complete, 1) : 0;
        }

        // MakeMKV lists its drive slots before opening the disc; the drive missing from that list,
        // or its "can't find any usable optical drives", means it never got as far as the disc.
        var driveMissing = saved == 0 && failed == 0
                           && ((driveListed && !driveSeen) || messages.Any(m => m.Code == NoDrivesCode));

        return new RipRunResult(saved, failed, messages, output.ToList(), driveMissing);
    }

    /// <summary>A short explanation of why a rip failed, from MakeMKV's own messages.</summary>
    public static string ExplainFailure(RipRunResult result)
    {
        if (result.DriveMissing)
            return $"MakeMKV lost sight of the drive, and it didn't come back within {DriveWaitLimit.TotalMinutes:0} minutes. "
                   + "Check the drive is plugged in and the disc is in it, then run Discern again to rip what's missing.";

        // The last real problem, not MakeMKV's closing "1 failed" summary.
        if (result.Messages.Where(m => m.Code != CopyCompleteWithFailuresCode).LastOrDefault(IsProblem) is { } problem)
            return Explain(problem);
        return result.TitlesFailed > 0
            ? "MakeMKV couldn't copy this title. The disc may be dirty or damaged there."
            : "MakeMKV stopped without saving the title.";
    }

    // MakeMKV's codes for its progress tasks, the same in every language: PRGT 5024 "Saving all
    // titles to MKV files", and its step PRGC 5017 "Saving to MKV file". (ShelfRip uses the same
    // two.) The tasks before it, such as 5018 "Scanning CD-ROM devices" and 3404 "Opening Blu-ray
    // disc", are reading, not ripping.
    private const int SaveTitlesTaskCode = 5024;
    private const int SaveTitleStepCode = 5017;

    private const int CopyCompleteCode = 5036;
    private const int CopyCompleteWithFailuresCode = 5037;
    private const int FailedToOpenDiscCode = 5010;
    private const int NoDrivesCode = 5042;
    private const int NoDriveState = 256;

    /// <summary>
    /// PRGV:current,total,max. The total is the progress of the current task (the latest PRGT),
    /// and starts again at 0 when the next task begins; the current is that of its step (PRGC).
    /// </summary>
    private static double Fraction(RobotLine progress)
    {
        var max = progress.Long(2, 65536);
        return max <= 0 ? 0 : Math.Clamp(progress.Long(1, 0) / (double)max, 0, 1);
    }

    private static int ParameterInt(MakeMkvMessage message, int index) =>
        index < message.Parameters.Count && int.TryParse(message.Parameters[index], out var value) ? value : 0;

    private static List<MakeMkvMessage> Messages(IEnumerable<string> output) =>
        output.Select(RobotLineParser.Parse)
            .OfType<RobotLine>()
            .Where(line => line.Kind == "MSG")
            .Select(line => new MakeMkvMessage(line.Int(0), line.Text(3), line.Fields.Skip(5).ToList()))
            .ToList();

    [GeneratedRegex(@"fail|error|expired|too old|registration|not registered|can't|cannot|unable", RegexOptions.IgnoreCase)]
    private static partial Regex ProblemWords();

    [GeneratedRegex(@"expired|too old|registration|not registered", RegexOptions.IgnoreCase)]
    private static partial Regex OutdatedWords();

    private static bool IsProblem(MakeMkvMessage message) =>
        message.Code == FailedToOpenDiscCode || message.Code == CopyCompleteWithFailuresCode || ProblemWords().IsMatch(message.Text);

    /// <summary>MakeMKV's message, plus what to do about the common ones.</summary>
    private static string Explain(MakeMkvMessage message)
    {
        var text = message.Text.TrimEnd('.');
        if (message.Code == FailedToOpenDiscCode)
            return $"MakeMKV: {text}. If the MakeMKV app is open, quit it, then try again. Otherwise check the disc is clean and inserted.";
        if (OutdatedWords().IsMatch(text))
            return $"MakeMKV: {text}. Update MakeMKV from makemkv.com, or enter the current beta key in the MakeMKV app.";
        return $"MakeMKV: {text}.";
    }

    private sealed class TitleBuilder(int index)
    {
        public int Index { get; } = index;
        public string? VideoSize { get; set; }
        public double? FrameRate { get; set; }
        private TimeSpan _duration;
        private int _chapters;
        private long _size;
        private string _source = "", _segments = "", _output = "";

        public void Set(int attribute, string value)
        {
            switch (attribute)
            {
                case DurationAttribute when Durations.TryParse(value, out var duration):
                    _duration = duration;
                    break;
                case ChapterCountAttribute when int.TryParse(value, out var chapters):
                    _chapters = chapters;
                    break;
                case SizeBytesAttribute when long.TryParse(value, out var size):
                    _size = size;
                    break;
                case SourceFileAttribute:
                    _source = value;
                    break;
                case SegmentsMapAttribute:
                    _segments = value;
                    break;
                case OutputFileAttribute:
                    _output = value;
                    break;
            }
        }

        private readonly SortedDictionary<int, TrackBuilder> _tracks = [];

        /// <summary>One SINFO attribute of stream <paramref name="stream"/>.</summary>
        public void SetTrack(int stream, int attribute, int code, string value)
        {
            if (!_tracks.TryGetValue(stream, out var track))
                _tracks[stream] = track = new TrackBuilder();
            switch (attribute)
            {
                case TypeAttribute:
                    track.Kind = code switch { 6201 => TrackKind.Video, 6202 => TrackKind.Audio, 6203 => TrackKind.Subtitles, _ => null };
                    break;
                case LanguageCodeAttribute:
                    track.LanguageCode = value;
                    break;
                case LanguageNameAttribute:
                    track.LanguageName = value;
                    break;
                case BitrateAttribute:
                    track.BitsPerSecond = DiscTrack.ParseBitrate(value);
                    break;
                case StreamFlagsAttribute when int.TryParse(value, out var flags):
                    track.Flags = flags;
                    break;
                case TreeInfoAttribute:
                    track.Description = value;
                    break;
            }
        }

        public DiscTitle Build() => new(Index, _duration, _chapters, _size, _source, _segments, _output, VideoSize,
            _tracks.Values.Where(t => t.Kind is not null)
                .Select(t => new DiscTrack(t.Kind!.Value, t.LanguageCode, t.LanguageName, t.Description, t.BitsPerSecond, t.Flags))
                .ToList()) { FrameRate = FrameRate };

        private sealed class TrackBuilder
        {
            public TrackKind? Kind;
            public string LanguageCode = "", LanguageName = "", Description = "";
            public long BitsPerSecond;
            public int Flags;
        }
    }
}
