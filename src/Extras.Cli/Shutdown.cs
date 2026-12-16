using System.Runtime.InteropServices;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// However the app ends, MakeMKV is stopped and this run's unfinished files are removed:
/// <list type="bullet">
/// <item>Ctrl+C while ripping stops the rip tidily and shows what was saved (see <see cref="WhileRipping"/>).</item>
/// <item>Ctrl+C at any other time, closing the terminal window, the system asking the app to quit
/// (logging out, shutting down), or a crash stops MakeMKV and removes unfinished files before the
/// app ends.</item>
/// <item>A force-quit or power cut gives the app no chance to clean up. MakeMKV may then keep
/// running until its rip ends, and the partial file stays in the film's hidden <c>.ripping</c>
/// folder; the next rip of that film offers to delete it.</item>
/// </list>
/// </summary>
internal static class Shutdown
{
    private static readonly List<PosixSignalRegistration> Registrations = [];
    private static LibraryWriter? _writer;
    private static Action? _onCtrlC;

    public static void Install()
    {
        Console.CancelKeyPress += (_, e) =>
        {
            if (Volatile.Read(ref _onCtrlC) is { } stopRip)
            {
                e.Cancel = true;
                stopRip();
            }
            else
            {
                // Say so, so the app never seems to just vanish.
                AnsiConsole.MarkupLine("\n[grey50]Stopped (Ctrl+C).[/]");
                StopEverything();
            }
        };

        // Closing the terminal window (SIGHUP), the system asking the app to quit (SIGTERM), Ctrl+\
        // (SIGQUIT). On Windows these are the console's close, shutdown and break events.
        foreach (var signal in new[] { PosixSignal.SIGHUP, PosixSignal.SIGTERM, PosixSignal.SIGQUIT })
        {
            try
            {
                Registrations.Add(PosixSignalRegistration.Create(signal, _ => StopEverything()));
            }
            catch (PlatformNotSupportedException)
            {
            }
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => StopEverything();

        // Closing the terminal window usually ends the app through this route: its next write to
        // the screen fails before the close signal has been handled. The same goes for any crash.
        AppDomain.CurrentDomain.UnhandledException += (_, _) => StopEverything();
    }

    /// <summary>
    /// While ripping: Ctrl+C calls <paramref name="stopRip"/> instead of ending the app, and if the
    /// app is closed some other way, <paramref name="writer"/>'s unfinished files are removed.
    /// Dispose the result when ripping ends.
    /// </summary>
    public static IDisposable WhileRipping(LibraryWriter writer, Action stopRip)
    {
        Volatile.Write(ref _writer, writer);
        Volatile.Write(ref _onCtrlC, stopRip);
        return new Ripping();
    }

    private static void StopEverything()
    {
        MakeMkvProcessRunner.StopAll();
        Volatile.Read(ref _writer)?.Dispose();
    }

    private sealed class Ripping : IDisposable
    {
        public void Dispose()
        {
            Volatile.Write(ref _onCtrlC, null);
            Volatile.Write(ref _writer, null);
        }
    }
}
