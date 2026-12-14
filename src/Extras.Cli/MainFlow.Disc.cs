using Extras.Core.MakeMkv;
using Spectre.Console;

namespace Extras.Cli;

internal sealed partial class MainFlow
{
    /// <summary>Finds a drive with a disc in it, asking the user to insert one if needed.</summary>
    private static async Task<OpticalDrive?> FindDiscAsync(MakeMkvClient makeMkv, CancellationToken cancellationToken)
    {
        Ui.Step("Disc");

        while (true)
        {
            IReadOnlyList<OpticalDrive> drives;
            try
            {
                drives = await AnsiConsole.Status().StartAsync(
                    "Looking for your disc drive…", _ => makeMkv.GetDrivesAsync(cancellationToken));
            }
            catch (MakeMkvException e)
            {
                Ui.Error(e.Message);
                if (Ui.Menu("What now?", [new Ui.Choice<string>("Try again", "retry"), new Ui.Choice<string>("Quit", null)]) is null)
                    return null;
                continue;
            }

            var withDisc = drives.Where(d => d.HasDisc).ToList();
            if (withDisc.Count == 1)
            {
                Ui.Success($"{DiscName(withDisc[0])} in the {withDisc[0].ShortName}");
                return withDisc[0];
            }

            if (withDisc.Count > 1)
            {
                var picked = Ui.Menu("Which disc?", withDisc.Select(d => new Ui.Choice<OpticalDrive>($"{DiscName(d)}  ({d.ShortName})", d)))!;
                Ui.Success($"{DiscName(picked)} in the {picked.ShortName}");
                return picked;
            }

            if (drives.Count == 0)
                Ui.Warning("No disc drive found. Connect your drive.");
            else if (drives.Any(d => d.State == DriveState.Loading))
                Ui.Info("The disc is still loading.");
            else
                Ui.Info($"Insert a disc in the {drives[0].ShortName}.");

            AnsiConsole.MarkupLine("  When it's ready, press [bold]Enter[/] to look again, or [bold]Q[/] to quit.");
            if (Ui.WaitForEnterOr(ConsoleKey.Q))
                return null;
        }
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
                    .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new ElapsedTimeColumn())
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
