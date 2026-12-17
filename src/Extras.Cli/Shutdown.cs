using System.Runtime.InteropServices;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Spectre.Console;

namespace Extras.Cli;

/// <summary>
/// However the app ends, MakeMKV is stopped and this run's unfinished files are removed:
/// <list type="bullet">
/// <item>Ctrl+C while ripping stops the rip tidily and shows what was saved (see <see cref="WhileRipping"/>).</item>
/// <item>Ctrl+C at any other time, or Q where the app waits for a key (<see cref="Quit"/>), says
/// so and ends the app the same way.</item>
/// <item>Closing the terminal window, the system asking the app to quit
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
    private static bool _savedSome;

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
                SayGoodbye();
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
        Volatile.Write(ref _savedSome, true);
        Volatile.Write(ref _writer, writer);
        Volatile.Write(ref _onCtrlC, stopRip);
        return new Ripping();
    }

    /// <summary>
    /// Quits now, as Ctrl+C does: says so, stops MakeMKV (it may be reading the disc in the
    /// background) and ends the app. For Q at the screens that wait for a single key.
    /// </summary>
    public static void Quit()
    {
        SayGoodbye();
        StopEverything();
        Environment.Exit(0);
    }

    /// <summary>
    /// A last line, so quitting reads as an ending rather than a crash. Ctrl+C may come while a
    /// question is showing, so it starts on a new line and shows the cursor again. It goes
    /// straight to the terminal: a menu or tick list on screen redraws itself under anything
    /// written through the app's console, which would leave the list below the goodbye.
    /// </summary>
    private static void SayGoodbye()
    {
        var library = Volatile.Read(ref _savedSome)
            ? "What was saved stays in your library."
            : "Nothing was saved to your library.";
        var terminal = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(Console.Out) });
        terminal.Cursor.Show();
        terminal.WriteLine();
        terminal.MarkupLine($"[{Theme.Muted}]Quit. {library}[/]");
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
