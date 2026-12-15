using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Extras.Core.TheDiscDb;

/// <summary>
/// Finds where the computer has mounted the disc in a drive, so its files can be fingerprinted.
/// MakeMKV names the drive by its device ("/dev/rdisk6" on macOS, "/dev/sr0" on Linux, "D:" on
/// Windows); the system's mount table says which folder that device appears as.
/// </summary>
public static partial class DiscMount
{
    /// <summary>
    /// The folder the disc is mounted at, e.g. "/Volumes/ET_40th_Anniversary_UPK75" or "D:\",
    /// or null if it isn't mounted (or can't be found).
    /// </summary>
    /// <param name="devicePath">The drive's device, as MakeMKV reports it.</param>
    /// <param name="volumeLabel">The disc's volume label, tried as a folder name if the mount table doesn't say.</param>
    public static string? FindRoot(string devicePath, string volumeLabel)
    {
        string? root = null;
        if (OperatingSystem.IsWindows())
            root = DriveLetter().IsMatch(devicePath) ? devicePath + "\\" : null;
        else if (OperatingSystem.IsMacOS())
            root = FromMacMountTable(devicePath, RunMount() ?? "");
        else if (OperatingSystem.IsLinux())
            root = FromLinuxMountTable(devicePath, ReadOrEmpty("/proc/mounts"));

        if (root is not null && Directory.Exists(root))
            return root;

        return LabelFolders(volumeLabel).FirstOrDefault(Directory.Exists);
    }

    /// <summary>
    /// Reads macOS's <c>mount</c> output, e.g. "/dev/disk6 on /Volumes/ET_40th_Anniversary_UPK75
    /// (udf, local, nodev, nosuid, read-only, noowners)". MakeMKV gives the raw device
    /// ("/dev/rdisk6"), which is mounted under its plain name ("/dev/disk6").
    /// </summary>
    public static string? FromMacMountTable(string devicePath, string table)
    {
        var device = devicePath.Replace("/dev/rdisk", "/dev/disk", StringComparison.Ordinal);
        foreach (var line in table.Split('\n'))
        {
            var match = MacMountLine().Match(line.TrimEnd('\r'));
            if (match.Success && match.Groups["device"].Value == device)
                return match.Groups["folder"].Value;
        }

        return null;
    }

    /// <summary>
    /// Reads Linux's <c>/proc/mounts</c>, e.g. "/dev/sr0 /media/me/THE_NORTHMAN udf ro 0 0",
    /// where spaces and other special characters in folder names are written in octal ("\040").
    /// </summary>
    public static string? FromLinuxMountTable(string devicePath, string table)
    {
        foreach (var line in table.Split('\n'))
        {
            var fields = line.Split(' ');
            if (fields.Length >= 2 && fields[0] == devicePath)
                return OctalEscape().Replace(fields[1], m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());
        }

        return null;
    }

    /// <summary>Where systems mount a disc by its label, when the mount table didn't say.</summary>
    private static IEnumerable<string> LabelFolders(string volumeLabel)
    {
        if (string.IsNullOrWhiteSpace(volumeLabel) || volumeLabel.IndexOfAny(['/', '\\']) >= 0)
            yield break;
        if (OperatingSystem.IsMacOS())
            yield return Path.Combine("/Volumes", volumeLabel);
        if (OperatingSystem.IsLinux())
        {
            yield return Path.Combine("/media", Environment.UserName, volumeLabel);
            yield return Path.Combine("/run/media", Environment.UserName, volumeLabel);
            yield return Path.Combine("/media", volumeLabel);
        }
    }

    private static string? RunMount()
    {
        try
        {
            // All three streams redirected, so the child never takes over the terminal (see MakeMkvProcessRunner).
            using var process = Process.Start(new ProcessStartInfo("/sbin/mount")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardOutputEncoding = Encoding.UTF8,
            });
            if (process is null)
                return null;
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(5000))
            {
                process.Kill();
                return null;
            }

            return output.Result;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    private static string ReadOrEmpty(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    [GeneratedRegex(@"^[A-Za-z]:$")]
    private static partial Regex DriveLetter();

    [GeneratedRegex(@"^(?<device>\S+) on (?<folder>.+) \([^()]*\)\s*$")]
    private static partial Regex MacMountLine();

    [GeneratedRegex(@"\\([0-7]{3})")]
    private static partial Regex OctalEscape();
}
