using System.Buffers.Binary;
using System.Text;

namespace Extras.Core.Tests.Renaming;

/// <summary>
/// Writes tiny but valid Matroska files: an EBML header, and a segment whose info gives any
/// running time and whose one video track gives any picture size. TagLib reads them the way it
/// reads MakeMKV's files, so a two-hour "film" takes a few hundred bytes (or as many as asked for,
/// padded with a Void element, to stand in for a big file).
/// </summary>
internal static class MiniMkv
{
    public static string Write(string path, TimeSpan duration, int width = 1920, int height = 1080, long sizeBytes = 0)
    {
        var info = Element(0x1549A966,
            UInt(0x2AD7B1, 1_000_000),
            Float(0x4489, duration.TotalMilliseconds),
            Utf8(0x4D80, "MiniMkv"),
            Utf8(0x5741, "MiniMkv"));
        var tracks = Element(0x1654AE6B,
            Element(0xAE,
                UInt(0xD7, 1),
                UInt(0x73C5, 1),
                UInt(0x83, 1),
                Utf8(0x86, "V_MPEG4/ISO/AVC"),
                Element(0xE0, UInt(0xB0, (ulong)width), UInt(0xBA, (ulong)height))));

        var header = Element(0x1A45DFA3,
            UInt(0x4286, 1), UInt(0x42F7, 1), UInt(0x42F2, 4), UInt(0x42F3, 8),
            Utf8(0x4282, "matroska"), UInt(0x4287, 4), UInt(0x4285, 2));

        var body = new List<byte[]> { info, tracks };
        var segmentSoFar = header.Length + Element(0x18538067, info, tracks).Length;
        if (sizeBytes > segmentSoFar + 16)
            body.Add(Void(sizeBytes - segmentSoFar));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        stream.Write(header);
        stream.Write(Element(0x18538067, body.ToArray()));
        return path;
    }

    /// <summary>A Void element exactly <paramref name="total"/> bytes long, ID and size included.</summary>
    private static byte[] Void(long total)
    {
        var data = new byte[total - 1 - 8];
        return [0xEC, .. Size(data.Length), .. data];
    }

    private static byte[] Element(uint id, params byte[][] children)
    {
        var data = children.SelectMany(c => c).ToArray();
        return [.. Id(id), .. Size(data.Length), .. data];
    }

    private static byte[] UInt(uint id, ulong value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        return Element(id, bytes);
    }

    private static byte[] Float(uint id, double value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        return Element(id, bytes);
    }

    private static byte[] Utf8(uint id, string value) => Element(id, Encoding.UTF8.GetBytes(value));

    private static byte[] Id(uint id) =>
        id > 0xFFFFFF ? [(byte)(id >> 24), (byte)(id >> 16), (byte)(id >> 8), (byte)id]
        : id > 0xFFFF ? [(byte)(id >> 16), (byte)(id >> 8), (byte)id]
        : id > 0xFF ? [(byte)(id >> 8), (byte)id]
        : [(byte)id];

    /// <summary>Always eight bytes: 0x01 then the size in seven.</summary>
    private static byte[] Size(long size)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, size);
        bytes[0] = 0x01;
        return bytes;
    }
}
