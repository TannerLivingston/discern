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
    public string Executable { get; } = executable;

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, Action<string> onLine, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var start = new ProcessStartInfo(Executable)
        {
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

        // Stopping kills makemkvcon, which ends its output and so the read loop below.
        await using var stop = cancellationToken.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
        });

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
