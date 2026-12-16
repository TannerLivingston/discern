namespace Extras.Core.Output;

/// <summary>
/// Whether two folders are on the same volume (drive, partition or network share), so moving a
/// file from one to the other is an instant rename rather than a copy. Reads only.
/// </summary>
public static class Volumes
{
    /// <summary>
    /// True when <paramref name="a"/> and <paramref name="b"/> look to be on the same volume. A
    /// guess, used to say beforehand whether moving will take a while; <see cref="LibraryWriter"/>
    /// moves files safely either way. When unsure, says false.
    /// </summary>
    public static bool Same(string a, string b)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                // C:\ and D:\, or \\nas\share. A mapped drive and the share it maps count as different.
                var rootA = Path.GetPathRoot(Path.GetFullPath(a));
                var rootB = Path.GetPathRoot(Path.GetFullPath(b));
                return !string.IsNullOrEmpty(rootA) && string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase);
            }

            var mounts = DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName).ToList();
            return MountPointOf(Resolve(a), mounts) == MountPointOf(Resolve(b), mounts);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The longest mount point that <paramref name="path"/> is in, e.g. "/Volumes/media" or "/".</summary>
    internal static string MountPointOf(string path, IEnumerable<string> mounts)
    {
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return mounts
            .Select(m => Path.TrimEndingDirectorySeparator(m))
            .Where(m => m.Length == 0 || m == "/"
                ? path.StartsWith('/')
                : string.Equals(path, m, comparison) || path.StartsWith(m + "/", comparison))
            .OrderByDescending(m => m.Length)
            .FirstOrDefault() ?? "/";
    }

    /// <summary>The path with symbolic links followed, so a link to a NAS folder counts as the NAS.</summary>
    private static string Resolve(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? "/";
        var current = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            var info = new FileInfo(current);
            if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
                current = Path.GetFullPath(target.FullName);
        }

        return current;
    }
}
