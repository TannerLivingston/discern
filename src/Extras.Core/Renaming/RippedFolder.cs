using System.Text.RegularExpressions;
using Extras.Core.MakeMkv;
using Extras.Core.Output;

namespace Extras.Core.Renaming;

/// <summary>One .mkv in the folder, and the title it stands for in <see cref="RippedFolder.Disc"/>.</summary>
public sealed record RippedFile(string Path, DiscTitle Title)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>An .mkv whose length couldn't be read, so it can't be identified and is left alone.</summary>
public sealed record UnreadableFile(string Path, long SizeBytes)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// A folder of .mkv files ripped earlier, e.g. with the MakeMKV app, read as if it were a disc:
/// each file becomes a <see cref="DiscTitle"/> with the file's length and size, so the same
/// matchers, checklist and layout name them as for a disc. Reads only; nothing is changed.
/// </summary>
/// <param name="Folder">The folder, as a full path.</param>
/// <param name="Files">The files whose length was read, in MakeMKV's order (title_t00, title_t01…).</param>
/// <param name="Unreadable">.mkv files whose length couldn't be read (e.g. a rip that was cut short).</param>
/// <param name="Disc">The files as a disc: one title per file, named after the folder.</param>
public sealed partial record RippedFolder(string Folder, IReadOnlyList<RippedFile> Files, IReadOnlyList<UnreadableFile> Unreadable, DiscInfo Disc)
{
    /// <summary>Every .mkv's size, readable or not.</summary>
    public long TotalBytes => Files.Sum(f => f.Title.SizeBytes) + Unreadable.Sum(f => f.SizeBytes);

    public int Count => Files.Count + Unreadable.Count;

    /// <summary>The folder's name, which MakeMKV takes from the disc's label (e.g. "THE_NORTHMAN").</summary>
    public string Name => Path.GetFileName(Folder);

    /// <summary>The file a title stands for.</summary>
    public RippedFile FileFor(DiscTitle title) => Files.First(f => f.Title.Index == title.Index);

    /// <summary>
    /// Reads every .mkv directly in <paramref name="folder"/> (not in folders inside it). Hidden
    /// files are skipped, such as the "._" files a Mac leaves on a NAS share.
    /// </summary>
    /// <param name="readDetails">Reads a file's length and picture size; <see cref="MkvDuration.TryReadDetails"/> unless given.</param>
    public static RippedFolder Read(string folder, Func<string, MkvDetails?>? readDetails = null)
    {
        readDetails ??= MkvDuration.TryReadDetails;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

        var paths = Directory.EnumerateFiles(full, "*", SearchOption.TopDirectoryOnly)
            .Where(p => Path.GetExtension(p).Equals(".mkv", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(p).StartsWith('.'))
            .Order(NaturalOrder.Instance)
            .ToList();

        // MakeMKV's own numbers (title_t07.mkv is title 7), when every file has a different one;
        // otherwise the files are numbered in order.
        var numbers = paths.Select(p => TitleNumber().Match(Path.GetFileNameWithoutExtension(p)) is { Success: true } m ? int.Parse(m.Groups[1].Value) : (int?)null).ToList();
        var useNumbers = numbers.All(n => n is not null) && numbers.Distinct().Count() == numbers.Count;

        var files = new List<RippedFile>();
        var unreadable = new List<UnreadableFile>();
        for (var i = 0; i < paths.Count; i++)
        {
            var path = paths[i];
            var size = new FileInfo(path).Length;
            if (readDetails(path) is not { } details)
            {
                unreadable.Add(new UnreadableFile(path, size));
                continue;
            }

            // MakeMKV reports whole seconds, and the matchers expect them.
            var length = TimeSpan.FromSeconds(Math.Round(details.Duration.TotalSeconds));
            var videoSize = details is { Width: { } w, Height: { } h } ? $"{w}x{h}" : null;
            var index = useNumbers ? numbers[i]!.Value : i;
            files.Add(new RippedFile(path, new DiscTitle(index, length, 0, size, "", "", Path.GetFileName(path), videoSize)));
        }

        var name = Path.GetFileName(full);
        var disc = new DiscInfo(name, name, "", files.Select(f => f.Title).ToList());
        return new RippedFolder(full, files, unreadable, disc);
    }

    /// <summary>MakeMKV's "_t07" at the end of a file name: title_t07, B1_t07, THE_NORTHMAN_t07.</summary>
    [GeneratedRegex(@"_t(\d{1,3})$", RegexOptions.IgnoreCase)]
    private static partial Regex TitleNumber();

    /// <summary>Orders "title_t2" before "title_t10", the way people count.</summary>
    private sealed partial class NaturalOrder : IComparer<string>
    {
        public static readonly NaturalOrder Instance = new();

        public int Compare(string? x, string? y)
        {
            var a = Parts().Split(Path.GetFileName(x ?? ""));
            var b = Parts().Split(Path.GetFileName(y ?? ""));
            for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                var order = long.TryParse(a[i], out var m) && long.TryParse(b[i], out var n)
                    ? m.CompareTo(n)
                    : string.Compare(a[i], b[i], StringComparison.OrdinalIgnoreCase);
                if (order != 0)
                    return order;
            }

            return a.Length.CompareTo(b.Length);
        }

        [GeneratedRegex(@"(\d+)")]
        private static partial Regex Parts();
    }
}
