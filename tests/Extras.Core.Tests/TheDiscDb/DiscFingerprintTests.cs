using Extras.Core.TheDiscDb;

namespace Extras.Core.Tests.TheDiscDb;

/// <summary>
/// Expected hashes were worked out separately (Python: MD5 over struct.pack("&lt;Q", size) for
/// each file in name order), the way TheDiscDB and ShelfRip compute them. The real E.T. 4K disc
/// gave 48638510CBEE2467839F26252379A5F9, which TheDiscDB found.
/// </summary>
public sealed class DiscFingerprintTests : IDisposable
{
    private readonly DirectoryInfo _disc = Directory.CreateTempSubdirectory("disc-");

    public void Dispose() => _disc.Delete(recursive: true);

    [Fact]
    public void A_blu_ray_is_fingerprinted_by_its_stream_file_sizes_in_name_order()
    {
        // Created out of order, beside files that don't count.
        AddFile("BDMV/STREAM/00003.m2ts", 350146560);
        AddFile("BDMV/STREAM/00001.m2ts", 12288);
        AddFile("BDMV/STREAM/00002.m2ts", 143259648);
        AddFile("BDMV/STREAM/notes.txt", 5);
        AddFile("BDMV/index.bdmv", 100);

        var fingerprint = DiscFingerprint.Read(_disc.FullName)!;

        Assert.Equal("F294850E0002EDAB4E5AFF9700D573E3", fingerprint.ContentHash);
        Assert.Equal("Blu-ray", fingerprint.Layout);
        Assert.Equal(3, fingerprint.FileCount);
        Assert.Null(fingerprint.LegacyHash);
        Assert.Equal(["F294850E0002EDAB4E5AFF9700D573E3"], fingerprint.Hashes);
    }

    [Fact]
    public void Folder_names_in_lower_case_are_found_too()
    {
        AddFile("bdmv/stream/00001.m2ts", 12288);
        AddFile("bdmv/stream/00002.m2ts", 143259648);
        AddFile("bdmv/stream/00003.m2ts", 350146560);

        Assert.Equal("F294850E0002EDAB4E5AFF9700D573E3", DiscFingerprint.Read(_disc.FullName)!.ContentHash);
    }

    [Fact]
    public void A_dvd_is_fingerprinted_by_its_ifo_bup_and_vob_files_with_the_older_all_files_hash_as_well()
    {
        AddFile("VIDEO_TS/VTS_01_1.VOB", 2048000);
        AddFile("VIDEO_TS/VIDEO_TS.IFO", 16384);
        AddFile("VIDEO_TS/VIDEO_TS.BUP", 16384);
        AddFile("VIDEO_TS/notes.txt", 7);

        var fingerprint = DiscFingerprint.Read(_disc.FullName)!;

        Assert.Equal("DVD", fingerprint.Layout);
        Assert.Equal(3, fingerprint.FileCount);
        Assert.Equal("9C3DEFCC867F196D4D6405000E3BA5D3", fingerprint.ContentHash);
        Assert.Equal("27A68A51E90886695C1EB1A8A05D2508", fingerprint.LegacyHash);
        Assert.Equal(["9C3DEFCC867F196D4D6405000E3BA5D3", "27A68A51E90886695C1EB1A8A05D2508"], fingerprint.Hashes);
    }

    [Fact]
    public void A_dvd_with_only_video_files_has_no_separate_older_hash()
    {
        AddFile("VIDEO_TS/VIDEO_TS.BUP", 16384);
        AddFile("VIDEO_TS/VIDEO_TS.IFO", 16384);
        AddFile("VIDEO_TS/VTS_01_1.VOB", 2048000);

        var fingerprint = DiscFingerprint.Read(_disc.FullName)!;

        Assert.Equal("9C3DEFCC867F196D4D6405000E3BA5D3", fingerprint.ContentHash);
        Assert.Null(fingerprint.LegacyHash);
    }

    [Fact]
    public void A_folder_that_isnt_a_disc_has_no_fingerprint()
    {
        AddFile("Documents/letter.txt", 10);

        Assert.Null(DiscFingerprint.Read(_disc.FullName));
        Assert.Null(DiscFingerprint.Read(Path.Combine(_disc.FullName, "missing")));
    }

    private void AddFile(string relativePath, long size)
    {
        var path = Path.Combine(_disc.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        stream.SetLength(size);
    }
}

public class DiscMountTests
{
    private const string MacMounts = """
        /dev/disk3s1s1 on / (apfs, sealed, local, read-only, journaled)
        devfs on /dev (devfs, local, nobrowse)
        //someone@nas._smb._tcp.local/media on /Volumes/media (smbfs, nodev, nosuid, mounted by someone)
        /dev/disk6 on /Volumes/ET_40th_Anniversary_UPK75 (udf, local, nodev, nosuid, read-only, noowners)
        /dev/disk7 on /Volumes/My Disc (2) (udf, local, nodev, nosuid, read-only, noowners)
        """;

    [Fact]
    public void On_macos_the_raw_device_is_found_under_its_plain_name()
    {
        Assert.Equal("/Volumes/ET_40th_Anniversary_UPK75", DiscMount.FromMacMountTable("/dev/rdisk6", MacMounts));
    }

    [Fact]
    public void On_macos_spaces_and_brackets_in_the_volume_name_are_kept()
    {
        Assert.Equal("/Volumes/My Disc (2)", DiscMount.FromMacMountTable("/dev/rdisk7", MacMounts));
    }

    [Fact]
    public void On_macos_a_device_that_isnt_mounted_has_no_folder()
    {
        Assert.Null(DiscMount.FromMacMountTable("/dev/rdisk66", MacMounts));
        Assert.Null(DiscMount.FromMacMountTable("/dev/rdisk6", ""));
    }

    [Fact]
    public void On_linux_escaped_characters_in_the_folder_are_decoded()
    {
        const string mounts = """
            /dev/nvme0n1p2 / ext4 rw,relatime 0 0
            /dev/sr0 /media/me/THE\040NORTHMAN udf ro,nosuid,nodev,relatime 0 0
            """;

        Assert.Equal("/media/me/THE NORTHMAN", DiscMount.FromLinuxMountTable("/dev/sr0", mounts));
        Assert.Null(DiscMount.FromLinuxMountTable("/dev/sr1", mounts));
    }
}
