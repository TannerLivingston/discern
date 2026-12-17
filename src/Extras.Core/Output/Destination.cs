using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Extras.Core.MakeMkv;

namespace Extras.Core.Output;

/// <summary>How the free space where a disc is saved compares with what its titles need.</summary>
public enum SpaceVerdict
{
    /// <summary>Room for the titles, with some to spare.</summary>
    Fits,

    /// <summary>Only just: less to spare than <see cref="DestinationReport.Margin"/>, so a rip may run out of room.</summary>
    Tight,

    /// <summary>Less free than the titles need.</summary>
    TooSmall,

    /// <summary>The free space couldn't be read, so nothing is known either way.</summary>
    Unknown,
}

/// <summary>Whether the folder a disc is saved in can be reached, and whether its titles fit there.</summary>
/// <param name="Folder">
/// The folder that was checked: the film's folder, or the library folder it will be created in.
/// Null when neither could be reached (e.g. the NAS share isn't connected, or didn't answer in time).
/// </param>
/// <param name="BytesNeeded">What the titles should take up (see <see cref="Destination.BytesNeeded"/>).</param>
/// <param name="BytesFree">Free space there for this user, or null if it couldn't be read.</param>
public sealed record DestinationReport(string? Folder, long BytesNeeded, long? BytesFree)
{
    public bool Reachable => Folder is not null;

    /// <summary>Room to leave beyond <see cref="BytesNeeded"/>, since it's an estimate.</summary>
    public long Margin => Destination.MarginFor(BytesNeeded);

    public SpaceVerdict Space => BytesFree switch
    {
        null => SpaceVerdict.Unknown,
        { } free when free < BytesNeeded => SpaceVerdict.TooSmall,
        { } free when free - BytesNeeded < Margin => SpaceVerdict.Tight,
        _ => SpaceVerdict.Fits,
    };
}

/// <summary>
/// Read-only checks on where a disc is about to be saved, usually a NAS share: is it still there,
/// and is there room. Nothing is written, so it never needs <see cref="LibraryWriter"/>.
/// </summary>
public static class Destination
{
    /// <summary>
    /// How long to wait for the folder to answer. A share whose NAS has gone away can keep the
    /// system waiting far longer than this before it gives up.
    /// </summary>
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Room to leave beyond MakeMKV's estimate: 2% of it, and at least 500 MB. The estimate is the
    /// titles' size on the disc, which the saved files rarely exceed.
    /// </summary>
    public static long MarginFor(long bytesNeeded) => Math.Max(500_000_000, bytesNeeded / 50);

    /// <summary>
    /// What <paramref name="titles"/> should take up once saved: MakeMKV's estimate of each title's
    /// size, less what leaving out audio languages saves.
    /// </summary>
    public static long BytesNeeded(IEnumerable<DiscTitle> titles, TrackLanguages languages) =>
        titles.Sum(title => Math.Max(0, title.SizeBytes - languages.BytesSaved(title)));

    /// <summary>
    /// Checks <paramref name="folder"/> (a film's folder, which may not exist yet) can be reached
    /// and how its free space compares with <paramref name="bytesNeeded"/>. Gives up after
    /// <see cref="AnswerTimeout"/> and reports it unreachable.
    /// </summary>
    public static DestinationReport Check(string folder, long bytesNeeded) =>
        Check(folder, bytesNeeded, Directory.Exists, FreeBytes, AnswerTimeout);

    internal static DestinationReport Check(
        string folder, long bytesNeeded, Func<string, bool> exists, Func<string, long?> freeBytes, TimeSpan timeout)
    {
        // On its own thread, so a share that has stopped answering can't hold the app up.
        var look = Task.Run(() =>
        {
            var existing = ExistingFolder(folder, exists);
            return (Folder: existing, Free: existing is null ? null : freeBytes(existing));
        });

        try
        {
            if (!look.Wait(timeout))
                return new DestinationReport(null, bytesNeeded, null);
        }
        catch (AggregateException)
        {
            return new DestinationReport(null, bytesNeeded, null);
        }

        return new DestinationReport(look.Result.Folder, bytesNeeded, look.Result.Free);
    }

    /// <summary>
    /// The folder itself if it exists, or else the one it will be created in (a film's folder is
    /// made when ripping starts). Null if neither exists. Goes up one level only: going further
    /// would reach <c>/Volumes</c> or the drive's root when a share isn't connected, and report
    /// the computer's own drive.
    /// </summary>
    private static string? ExistingFolder(string folder, Func<string, bool> exists)
    {
        var path = Path.TrimEndingDirectorySeparator(folder);
        if (exists(path))
            return path;

        var parent = Path.GetDirectoryName(path);
        return !string.IsNullOrEmpty(parent) && exists(parent) ? parent : null;
    }

    /// <summary>
    /// The free space this user can write to on the volume holding <paramref name="folder"/>, an
    /// existing folder: the computer's own drive, a share mounted under <c>/Volumes</c> or
    /// <c>/mnt</c>, a Windows drive letter, or a <c>\\server\share</c> path. Null if it can't be read.
    /// </summary>
    public static long? FreeBytes(string folder)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return FreeBytesOnWindows(folder);

            // On macOS and Linux this asks statfs about the path itself, which reports the volume
            // it's on whether or not the path is where that volume is mounted.
            var drive = new DriveInfo(folder);
            return drive.TotalSize > 0 ? drive.AvailableFreeSpace : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// <see cref="DriveInfo"/> on Windows only takes drive letters; GetDiskFreeSpaceEx takes any
    /// folder, <c>\\server\share</c> paths included, as long as it ends in a backslash. It counts
    /// the user's disk quota, if there is one.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static long? FreeBytesOnWindows(string folder)
    {
        var path = Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar;
        if (!GetDiskFreeSpaceEx(path, out var available, out var total, out _) || total == 0)
            return null;
        return (long)Math.Min(available, long.MaxValue);
    }

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string directoryName, out ulong freeBytesAvailable, out ulong totalNumberOfBytes, out ulong totalNumberOfFreeBytes);
}
