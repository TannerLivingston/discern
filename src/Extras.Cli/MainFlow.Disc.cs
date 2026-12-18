using Extras.Core;
using Extras.Core.MakeMkv;
using Spectre.Console;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>How often the drives are checked while waiting for a disc.</summary>
    private static readonly TimeSpan DriveCheckEvery = TimeSpan.FromSeconds(3);

    /// <summary>The drives as last checked, or why they couldn't be, or that the user quit.</summary>
    private sealed record DriveCheck(IReadOnlyList<OpticalDrive> Drives, MakeMkvException? Error = null, bool Quit = false);

    /// <summary>Finds a drive with a disc in it, waiting for one to be inserted and loaded if needed.</summary>
    private static async Task<OpticalDrive?> FindDiscAsync(MakeMkvClient makeMkv, CancellationToken cancellationToken)
    {
        Ui.Step("Disc", Ui.Stage.Disc);

        if (MakeMkvProcessRunner.OthersRunning() > 0)
        {
            var monitor = OperatingSystem.IsWindows() ? "Task Manager" : OperatingSystem.IsMacOS() ? "Activity Monitor" : "your system monitor";
            Ui.Warning("MakeMKV is already running: the MakeMKV app is open, or a rip from a copy of this app that was force-quit is still going. "
                + $"Only one program can use the drive at a time, so if reading the disc fails, quit the MakeMKV app, or stop \"makemkvcon\" in {monitor}.");
        }

        while (true)
        {
            var check = await WaitForDiscAsync(makeMkv, cancellationToken);
            if (check.Quit)
            {
                Shutdown.Quit();
                return null;
            }

            if (check.Error is not null)
            {
                Ui.Error(check.Error.Message);
                if (Ui.Menu("What now?", [new Ui.Choice<string>("Try again", "retry"), new Ui.Choice<string>("Quit", null)]) is null)
                    return null;
                continue;
            }

            var withDisc = check.Drives.Where(d => d.HasDisc).ToList();
            var picked = withDisc.Count == 1
                ? withDisc[0]
                : Ui.Menu("Which disc?", withDisc.Select(d => new Ui.Choice<OpticalDrive>($"{DiscName(d)}  ({d.ShortName})", d)))!;
            Ui.Success($"{DiscName(picked)} in the {picked.ShortName}");
            return picked;
        }
    }

    /// <summary>
    /// Checks the drives every few seconds, showing what each one reports on a live line, until
    /// one has a disc ready, MakeMKV fails, or the user presses Q. Enter checks again at once.
    /// </summary>
    private static async Task<DriveCheck> WaitForDiscAsync(MakeMkvClient makeMkv, CancellationToken cancellationToken)
    {
        var loadingSince = new Dictionary<int, DateTime>();

        // The explanation is written between the first check's live line and the waiting one,
        // not during either: a live line doesn't clear what's left of itself when something is
        // written above it, so a short last line of text would end in "…king for your disc drive…".
        var check = await Ui.Status().StartAsync("Looking for your disc drive…", _ => CheckAsync());
        if (check.Result is { } found)
            return found;

        Ui.Info($"Waiting for a disc. This carries on by itself once the drive has loaded one (it checks every {DriveCheckEvery.TotalSeconds:0} seconds). Press Q to quit.");

        DriveCheck? result = null;
        await Ui.Status().StartAsync(DriveStatus(check.Drives, loadingSince, check.CheckedAt), async status =>
        {
            while (true)
            {
                while (DateTime.Now - check.CheckedAt < DriveCheckEvery)
                {
                    status.Status(DriveStatus(check.Drives, loadingSince, check.CheckedAt));
                    var key = Ui.KeyPressed();
                    if (key == ConsoleKey.Q)
                    {
                        result = new DriveCheck(check.Drives, Quit: true);
                        return;
                    }

                    if (key == ConsoleKey.Enter)
                        break;
                    await Task.Delay(200, cancellationToken);
                }

                check = await CheckAsync();
                if (check.Result is { } ready)
                {
                    result = ready;
                    return;
                }
            }
        });

        return result!;

        // One look at the drives: a result once one has a disc or MakeMKV fails, otherwise what they report.
        async Task<(DriveCheck? Result, IReadOnlyList<OpticalDrive> Drives, DateTime CheckedAt)> CheckAsync()
        {
            IReadOnlyList<OpticalDrive> drives;
            try
            {
                drives = await makeMkv.GetDrivesAsync(cancellationToken);
            }
            catch (MakeMkvException e)
            {
                return (new DriveCheck([], e), [], DateTime.Now);
            }

            var checkedAt = DateTime.Now;
            if (drives.Any(d => d.HasDisc))
                return (new DriveCheck(drives), drives, checkedAt);

            foreach (var drive in drives)
            {
                if (drive.State == DriveState.Loading)
                    loadingSince.TryAdd(drive.Index, checkedAt);
                else
                    loadingSince.Remove(drive.Index);
            }

            return (null, drives, checkedAt);
        }
    }

    /// <summary>One line: what each drive reports, e.g. "HL-DT-ST BD-RE BU40N: loading the disc (0:24) · checked 2 s ago".</summary>
    private static string DriveStatus(IReadOnlyList<OpticalDrive> drives, IReadOnlyDictionary<int, DateTime> loadingSince, DateTime checkedAt)
    {
        var now = DateTime.Now;
        var states = drives.Count == 0
            ? "No disc drive found yet. It may be waking up; if it's unplugged, connect it."
            : string.Join("  ·  ", drives.Select(d => $"{d.ShortName}: {Describe(d)}"));
        var ago = (int)(now - checkedAt).TotalSeconds;
        return $"{Markup.Escape(states)}  [{Theme.Muted}]· checked {(ago == 0 ? "just now" : $"{ago} s ago")}[/]";

        string Describe(OpticalDrive drive) => drive.State switch
        {
            DriveState.Empty => "no disc",
            DriveState.TrayOpen => "tray open",
            DriveState.Loading => $"loading the disc ({Durations.Format(now - loadingSince[drive.Index])})",
            _ => "not ready",
        };
    }

    private static string DiscName(OpticalDrive drive) => drive.DiscName.Length > 0 ? drive.DiscName : "A disc";

    /// <summary>Waits for the background scan, showing its progress, and offers a retry if it fails.</summary>
    private async Task<DiscInfo?> WaitForScanAsync(BackgroundScan scan, OpticalDrive drive)
    {
        Ui.Step("Reading the disc");

        while (true)
        {
            if (!scan.Task.IsCompleted)
            {
                await AnsiConsole.Progress()
                    .AutoClear(true)
                    .Columns(new TaskDescriptionColumn(), Ui.Bar(), new PercentageColumn(), new ElapsedTimeColumn())
                    .StartAsync(async context =>
                    {
                        var task = context.AddTask("Reading the disc's titles", maxValue: 100);
                        while (!scan.Task.IsCompleted)
                        {
                            task.Value = scan.Progress * 100;
                            await Task.WhenAny(scan.Task, Task.Delay(250));
                        }

                        task.Value = 100;
                    });
            }

            try
            {
                var result = await scan.Task;
                runLog.Save($"scan-{drive.DiscName}", result.Output);
                var disc = result.Disc;
                var name = disc.Name.Length > 0 ? disc.Name : DiscName(drive);
                Ui.Success($"{name}: {disc.Titles.Count} titles ({(disc.Type.Length > 0 ? disc.Type : "disc")})");
                return disc;
            }
            catch (MakeMkvException e)
            {
                var log = runLog.Save($"scan-failed-{drive.DiscName}", e.Output);
                Ui.Error(e.Message);
                if (log is not null)
                    Ui.Info($"MakeMKV's full output is in {log}");
                if (Ui.Menu("What now?", [new Ui.Choice<string>("Read the disc again", "retry"), new Ui.Choice<string>("Quit", null)]) is null)
                    return null;
                scan.Restart();
            }
        }
    }

    /// <summary>
    /// Reads the disc while the user is busy finding the film. Stopping (or quitting the app)
    /// stops makemkvcon.
    /// </summary>
    private sealed class BackgroundScan : IDisposable
    {
        private readonly MakeMkvClient _makeMkv;
        private readonly OpticalDrive _drive;
        private readonly CancellationTokenSource _stop;
        private double _progress;

        public BackgroundScan(MakeMkvClient makeMkv, OpticalDrive drive, CancellationToken cancellationToken)
        {
            _makeMkv = makeMkv;
            _drive = drive;
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task = Start();
        }

        public Task<DiscScan> Task { get; private set; }

        public double Progress => Volatile.Read(ref _progress);

        public void Restart() => Task = Start();

        private Task<DiscScan> Start()
        {
            Volatile.Write(ref _progress, 0);
            var progress = new Ui.Callback<double>(value => Volatile.Write(ref _progress, value));
            return System.Threading.Tasks.Task.Run(() => _makeMkv.ScanAsync(_drive.Index, progress, _stop.Token));
        }

        public void Dispose()
        {
            _stop.Cancel();
            try
            {
                Task.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
                // Cancelled or failed; either way it's stopped.
            }

            _stop.Dispose();
        }
    }
}
