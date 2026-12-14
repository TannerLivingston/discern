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
    private const int NameAttribute = 2;
    private const int VolumeNameAttribute = 32;

    public int MinLengthSeconds { get; } = minLengthSeconds;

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
                    case "SINFO" when line.Int(2) == VideoSizeAttribute && Title(line.Int(0)).VideoSize is null:
                        Title(line.Int(0)).VideoSize = line.Text(4);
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
    /// Rips one title into <paramref name="folder"/>, which should be empty. MakeMKV reads the
    /// disc's structure again first, then copies the title.
    /// </summary>
    public async Task<RipRunResult> RipTitleAsync(
        int driveIndex, int titleIndex, string folder, IProgress<RipProgress>? progress, CancellationToken cancellationToken)
    {
        var output = new List<string>();
        string? stage = null;

        await runner.RunAsync(
            ["-r", "--progress=-same", $"--minlength={MinLengthSeconds}", "mkv", $"disc:{driveIndex}", titleIndex.ToString(), folder],
            raw =>
            {
                output.Add(raw);
                var line = RobotLineParser.Parse(raw);
                switch (line?.Kind)
                {
                    case "PRGT":
                        stage = line.Text(2);
                        break;
                    case "PRGV":
                        progress?.Report(new RipProgress(Fraction(line), stage));
                        break;
                }
            },
            cancellationToken);

        var messages = Messages(output);
        int saved = 0, failed = 0;
        if (messages.LastOrDefault(m => m.Code is CopyCompleteCode or CopyCompleteWithFailuresCode) is { } complete)
        {
            saved = ParameterInt(complete, 0);
            failed = complete.Code == CopyCompleteWithFailuresCode ? ParameterInt(complete, 1) : 0;
        }

        return new RipRunResult(saved, failed, messages, output);
    }

    /// <summary>A short explanation of why a rip failed, from MakeMKV's own messages.</summary>
    public static string ExplainFailure(RipRunResult result)
    {
        // The last real problem, not MakeMKV's closing "1 failed" summary.
        if (result.Messages.Where(m => m.Code != CopyCompleteWithFailuresCode).LastOrDefault(IsProblem) is { } problem)
            return Explain(problem);
        return result.TitlesFailed > 0
            ? "MakeMKV couldn't copy this title. The disc may be dirty or damaged there."
            : "MakeMKV stopped without saving the title.";
    }

    private const int CopyCompleteCode = 5036;
    private const int CopyCompleteWithFailuresCode = 5037;
    private const int FailedToOpenDiscCode = 5010;

    /// <summary>PRGV:current,total,max. The total is the whole job's progress.</summary>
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

        public DiscTitle Build() => new(Index, _duration, _chapters, _size, _source, _segments, _output, VideoSize);
    }
}
