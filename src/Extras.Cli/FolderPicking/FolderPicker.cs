using System.Diagnostics;

namespace Extras.Cli.FolderPicking;

public enum PickOutcome
{
    Picked,
    Cancelled,

    /// <summary>No folder window could be shown; the caller should ask for a typed path instead.</summary>
    Unavailable,
}

public sealed record PickResult(PickOutcome Outcome, string? Path = null, string? Reason = null);

/// <summary>
/// Opens the operating system's own folder chooser from this console app: Finder's dialog on
/// macOS, File Explorer's on Windows, zenity or kdialog on Linux.
/// </summary>
public static class FolderPicker
{
    // One AppleScript line per -e argument. Arguments after the script arrive as argv.
    private static readonly string[] MacScript =
    [
        "on run argv",
        "  activate",
        "  try",
        "    if (count of argv) > 1 then",
        "      set chosenFolder to choose folder with prompt (item 1 of argv) default location (POSIX file (item 2 of argv))",
        "    else",
        "      set chosenFolder to choose folder with prompt (item 1 of argv)",
        "    end if",
        "  on error number -128",
        "    return \"\"",
        "  end try",
        "  return POSIX path of chosenFolder",
        "end run",
    ];

    /// <param name="prompt">Shown in the dialog.</param>
    /// <param name="startFolder">Where the dialog opens, if it exists.</param>
    public static PickResult Pick(string prompt, string? startFolder)
    {
        if (IsRemoteSession())
            return Unavailable("this is a remote (SSH) session, so the window would open on the other computer");

        var start = startFolder is not null && Directory.Exists(startFolder) ? startFolder : null;

        try
        {
            if (OperatingSystem.IsMacOS())
                return PickOnMac(prompt, start);
            if (OperatingSystem.IsWindows())
                return WindowsFolderDialog.Pick(prompt, start);
            if (OperatingSystem.IsLinux())
                return PickOnLinux(prompt, start);
        }
        catch (Exception e)
        {
            // Any failure to show a window falls back to typing a path; say why.
            return Unavailable(e.Message);
        }

        return Unavailable("no folder window is available on this system");
    }

    private static PickResult PickOnMac(string prompt, string? start)
    {
        var arguments = MacScript.SelectMany(line => new[] { "-e", line }).ToList();
        arguments.Add(prompt);
        if (start is not null)
            arguments.Add(start);

        var (exitCode, output, error) = Run("/usr/bin/osascript", arguments);
        if (exitCode != 0)
            return Unavailable(error.Trim());

        var path = output.Trim();
        return path.Length == 0 ? new PickResult(PickOutcome.Cancelled) : Picked(path);
    }

    private static PickResult PickOnLinux(string prompt, string? start)
    {
        var hasDesktop = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
                         || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        if (!hasDesktop)
            return Unavailable("no graphical desktop was found");

        List<string> arguments;
        string program;
        if (FindOnPath("zenity") is { } zenity)
        {
            program = zenity;
            arguments = ["--file-selection", "--directory", $"--title={prompt}"];
            if (start is not null)
                arguments.Add($"--filename={start}/");
        }
        else if (FindOnPath("kdialog") is { } kdialog)
        {
            program = kdialog;
            arguments = ["--getexistingdirectory", start ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "--title", prompt];
        }
        else
        {
            return Unavailable("installing zenity or kdialog would let this open a folder window");
        }

        // Both tools exit 0 with the path on OK and 1 on Cancel.
        var (exitCode, output, error) = Run(program, arguments);
        return exitCode switch
        {
            0 when output.Trim().Length > 0 => Picked(output.Trim()),
            1 => new PickResult(PickOutcome.Cancelled),
            _ => Unavailable(error.Trim()),
        };
    }

    private static PickResult Picked(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        return new PickResult(PickOutcome.Picked, trimmed.Length == 0 ? path : trimmed);
    }

    private static PickResult Unavailable(string reason) =>
        new(PickOutcome.Unavailable, Reason: string.IsNullOrWhiteSpace(reason) ? "unknown error" : reason);

    private static bool IsRemoteSession() =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SSH_CONNECTION"))
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SSH_TTY"));

    private static (int ExitCode, string Output, string Error) Run(string program, IEnumerable<string> arguments)
    {
        var startInfo = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException($"Couldn't start {program}.");
        var errorTask = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, errorTask.Result);
    }

    private static string? FindOnPath(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(directory => Path.Combine(directory, program))
        .FirstOrDefault(File.Exists);
}
