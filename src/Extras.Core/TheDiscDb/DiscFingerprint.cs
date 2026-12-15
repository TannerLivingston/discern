using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Extras.Core.TheDiscDb;

/// <summary>
/// The fingerprint TheDiscDB finds a disc by (its "content hash"): an MD5 of the sizes of the
/// disc's video files, each as an 8-byte little-endian number, in name order. Blu-ray and 4K
/// discs use <c>BDMV/STREAM/*.m2ts</c>; DVDs use the <c>.IFO</c>, <c>.BUP</c> and <c>.VOB</c>
/// files in <c>VIDEO_TS</c>. Only file sizes are read, never the files themselves, so it takes a
/// moment even while MakeMKV is reading the disc.
/// </summary>
/// <param name="ContentHash">The hash, as TheDiscDB writes it (upper-case hex).</param>
/// <param name="LegacyHash">DVDs only: the older hash over every file in VIDEO_TS, which some early entries use. Null when it's the same.</param>
/// <param name="Layout">"Blu-ray" (including 4K) or "DVD".</param>
/// <param name="FileCount">How many files went into <see cref="ContentHash"/>.</param>
public sealed record DiscFingerprint(string ContentHash, string? LegacyHash, string Layout, int FileCount)
{
    /// <summary>Every hash the disc may be listed under.</summary>
    public IReadOnlyList<string> Hashes => LegacyHash is null ? [ContentHash] : [ContentHash, LegacyHash];

    /// <summary>
    /// Reads the fingerprint of the disc mounted at <paramref name="root"/>, e.g.
    /// "/Volumes/ET_40th_Anniversary_UPK75" or "D:\". Null if it isn't a DVD or Blu-ray, or its
    /// files can't be listed.
    /// </summary>
    public static DiscFingerprint? Read(string root)
    {
        try
        {
            if (FindFolder(root, "BDMV", "STREAM") is { } stream)
            {
                var streams = Files(stream).Where(f => HasExtension(f, ".m2ts")).ToList();
                if (streams.Count > 0)
                    return new DiscFingerprint(Hash(streams.Select(f => f.Length)), null, "Blu-ray", streams.Count);
            }

            if (FindFolder(root, "VIDEO_TS") is { } videoTs)
            {
                var all = Files(videoTs);
                var video = all.Where(f => HasExtension(f, ".ifo") || HasExtension(f, ".bup") || HasExtension(f, ".vob")).ToList();
                if (video.Count > 0)
                {
                    var hash = Hash(video.Select(f => f.Length));
                    var legacy = Hash(all.Select(f => f.Length));
                    return new DiscFingerprint(hash, legacy == hash ? null : legacy, "DVD", video.Count);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The disc was ejected, or isn't readable as files: there's nothing to look up.
        }

        return null;
    }

    /// <summary>MD5 over each size as an 8-byte little-endian number.</summary>
    internal static string Hash(IEnumerable<long> sizes)
    {
        var bytes = new List<byte>();
        Span<byte> size = stackalloc byte[8];
        foreach (var length in sizes)
        {
            BinaryPrimitives.WriteInt64LittleEndian(size, length);
            bytes.AddRange(size.ToArray());
        }

        return Convert.ToHexString(MD5.HashData(bytes.ToArray()));
    }

    /// <summary>The folder's files in name order (by character code, as TheDiscDB sorts them).</summary>
    private static List<FileInfo> Files(DirectoryInfo folder) =>
        folder.EnumerateFiles().OrderBy(f => f.Name, StringComparer.Ordinal).ToList();

    private static bool HasExtension(FileInfo file, string extension) =>
        file.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Follows the folder names in any letter case, since some systems mount discs in lower case.</summary>
    private static DirectoryInfo? FindFolder(string root, params string[] names)
    {
        var current = new DirectoryInfo(root);
        foreach (var name in names)
        {
            if (!current.Exists)
                return null;
            var matches = current.EnumerateDirectories()
                .Where(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matches.Count != 1)
                return null;
            current = matches[0];
        }

        return current;
    }
}
