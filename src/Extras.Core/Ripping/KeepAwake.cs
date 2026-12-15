using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Extras.Core.Ripping;

/// <summary>
/// Keeps the computer from sleeping while it's held, so a long rip isn't cut short. The screen
/// may still turn off. Best effort: where it can't be done, <see cref="Active"/> is false and
/// nothing else changes.
/// <list type="bullet">
/// <item>macOS: <c>caffeinate -i -w</c> with the app's process id, which also ends if the app is force-quit.</item>
/// <item>Windows: <c>SetThreadExecutionState</c> on a thread of its own, which Windows undoes when the app ends.</item>
/// <item>Linux: <c>systemd-inhibit</c>, waiting on the app's process with <c>tail --pid</c>.</item>
/// </list>
/// </summary>
public sealed partial class KeepAwake : IDisposable
{
    private readonly Process? _helper;
    private readonly ManualResetEventSlim? _release;
    private readonly Thread? _thread;

    private KeepAwake(Process? helper, ManualResetEventSlim? release, Thread? thread, bool active)
    {
        _helper = helper;
        _release = release;
        _thread = thread;
        Active = active;
    }

    /// <summary>True when sleep is actually being held off.</summary>
    public bool Active { get; }

    public static KeepAwake Start()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return StartOnWindows();
            if (OperatingSystem.IsMacOS())
                return Helper("/usr/bin/caffeinate", "-i", "-w", Environment.ProcessId.ToString());
            if (OperatingSystem.IsLinux())
                return Helper("systemd-inhibit", "--what=sleep:idle", "--who=Discern", "--why=Ripping a disc", "--mode=block",
                    "tail", $"--pid={Environment.ProcessId}", "-f", "/dev/null");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or EntryPointNotFoundException or DllNotFoundException)
        {
        }

        return new KeepAwake(null, null, null, active: false);
    }

    private static KeepAwake Helper(string executable, params string[] arguments)
    {
        // Its input is redirected, as makemkvcon's is, so it can't take keys typed at the app's prompts.
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        var process = Process.Start(start);
        // A helper that stops at once (e.g. systemd-inhibit without a session) isn't holding anything.
        if (process is null || process.WaitForExit(200))
        {
            process?.Dispose();
            return new KeepAwake(null, null, null, active: false);
        }

        return new KeepAwake(process, null, null, active: true);
    }

    private const uint ContinuousFlag = 0x80000000;
    private const uint SystemRequiredFlag = 0x00000001;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    // The setting belongs to the thread that makes it, so it gets a thread that lives as long as it's held.
    private static KeepAwake StartOnWindows()
    {
        var release = new ManualResetEventSlim();
        var started = new ManualResetEventSlim();
        var active = false;
        var thread = new Thread(() =>
        {
            active = SetThreadExecutionState(ContinuousFlag | SystemRequiredFlag) != 0;
            started.Set();
            release.Wait();
            SetThreadExecutionState(ContinuousFlag);
        })
        {
            IsBackground = true,
            Name = "Keep awake while ripping",
        };
        thread.Start();
        started.Wait(TimeSpan.FromSeconds(5));
        started.Dispose();
        return new KeepAwake(null, release, thread, active);
    }

    public void Dispose()
    {
        if (_helper is not null)
        {
            try
            {
                if (!_helper.HasExited)
                    _helper.Kill();
            }
            catch (InvalidOperationException)
            {
            }

            _helper.Dispose();
        }

        if (_release is not null)
        {
            _release.Set();
            _thread?.Join(TimeSpan.FromSeconds(2));
            _release.Dispose();
        }
    }
}
