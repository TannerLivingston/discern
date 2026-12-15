using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace Extras.Core.MakeMkv;

/// <summary>Runs makemkvcon and hands back each output line. Swapped for recorded output in tests.</summary>
public interface IMakeMkvRunner
{
    /// <summary>
    /// Runs makemkvcon with <paramref name="arguments"/>, calling <paramref name="onLine"/> for each
    /// line it prints. Cancelling stops makemkvcon and throws <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<int> RunAsync(IReadOnlyList<string> arguments, Action<string> onLine, CancellationToken cancellationToken);
}

public sealed class MakeMkvProcessRunner(string executable) : IMakeMkvRunner
{
    /// <summary>Every makemkvcon this app has started and that hasn't finished yet.</summary>
    private static readonly ConcurrentDictionary<Process, byte> Running = new();

    public string Executable { get; } = executable;

    /// <summary>
    /// Stops every makemkvcon this app started, e.g. because the app is being closed. Each one's
    /// <see cref="RunAsync"/> then ends. Safe to call from any thread, and more than once.
    /// </summary>
    public static void StopAll()
    {
        foreach (var process in Running.Keys)
            Stop(process);
    }

    /// <summary>
    /// How many makemkvcon programs are running that this app didn't start: the MakeMKV app keeps
    /// one running while it's open, and a rip can outlive a copy of this app that was force-quit.
    /// </summary>
    public static int OthersRunning()
    {
        var ours = Running.Keys.Select(SafeId).ToHashSet();
        var others = 0;
        foreach (var name in new[] { "makemkvcon", "makemkvcon64" })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    if (!ours.Contains(SafeId(process)))
                        others++;
                }
            }
        }

        return others;
    }

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, Action<string> onLine, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Input is redirected too (and never written to), so makemkvcon doesn't share the terminal
        // with the app: it can't take keys typed at the app's prompts, and .NET doesn't switch the
        // terminal's settings over to it while it runs.
        var start = new ProcessStartInfo(Executable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new MakeMkvException($"Couldn't start MakeMKV ({Executable}): {e.Message}", inner: e);
        }

        Running.TryAdd(process, 0);
        try
        {
            // Stopping kills makemkvcon, which ends its output and so the read loop below.
            await using var stop = cancellationToken.Register(() => Stop(process));

            var errors = Task.Run(async () =>
            {
                while (await process.StandardError.ReadLineAsync() is { } line)
                    onLine(line);
            });

            while (await process.StandardOutput.ReadLineAsync() is { } line)
                onLine(line);

            await errors;
            await process.WaitForExitAsync(CancellationToken.None);
            cancellationToken.ThrowIfCancellationRequested();
            return process.ExitCode;
        }
        finally
        {
            Running.TryRemove(process, out _);
        }
    }

    /// <summary>Kills makemkvcon and anything it started. Does nothing if it has already finished.</summary>
    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            // Already exited, or exiting.
        }
    }

    private static int SafeId(Process process)
    {
        try
        {
            return process.Id;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
    }
}

/// <summary>Finds makemkvcon where MakeMKV installs it on each system.</summary>
public static class MakeMkvLocator
{
    public static IEnumerable<string> CandidatePaths()
    {
        if (OperatingSystem.IsMacOS())
        {
            yield return "/Applications/MakeMKV.app/Contents/MacOS/makemkvcon";
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications/MakeMKV.app/Contents/MacOS/makemkvcon");
        }
        else if (OperatingSystem.IsWindows())
        {
            foreach (var programFiles in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
            {
                var folder = Path.Combine(Environment.GetFolderPath(programFiles), "MakeMKV");
                yield return Path.Combine(folder, "makemkvcon64.exe");
                yield return Path.Combine(folder, "makemkvcon.exe");
            }
        }
        else
        {
            yield return "/usr/bin/makemkvcon";
            yield return "/usr/local/bin/makemkvcon";
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                yield return Path.Combine(folder, "makemkvcon");
        }
    }

    /// <summary>The configured path if it exists, otherwise the first standard location that does.</summary>
    public static string? Find(string? configuredPath) =>
        !string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath)
            ? configuredPath
            : CandidatePaths().FirstOrDefault(File.Exists);
}
