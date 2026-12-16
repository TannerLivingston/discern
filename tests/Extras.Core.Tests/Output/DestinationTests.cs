using System.Diagnostics;
using Extras.Core.MakeMkv;
using Extras.Core.Output;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Output;

/// <summary>
/// The tests on real folders run in a temporary folder. To check a NAS share (a mounted
/// <c>/Volumes/...</c> share, a mapped drive or a <c>\\nas\share</c> path), set EXTRAS_TEST_FOLDER
/// to a folder there; nothing is written in it.
/// </summary>
public class DestinationTests : IDisposable
{
    private static readonly string? SharedFolder = Environment.GetEnvironmentVariable("EXTRAS_TEST_FOLDER") is { Length: > 0 } folder ? folder : null;

    private readonly string _temp = Directory.CreateTempSubdirectory("destination-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    /// <summary>The folder the real-folder tests look at: the NAS one if set, otherwise a temporary one.</summary>
    private string Library => SharedFolder ?? _temp;

    private const long GB = 1_000_000_000;

    private static DestinationReport CheckWith(long needed, long? free, string folder = "/Volumes/media/Movies/Film (2020)") =>
        Destination.Check(folder, needed, _ => true, _ => free, TimeSpan.FromSeconds(5));

    [Fact]
    public void Free_space_is_read_for_a_real_folder()
    {
        Assert.True(Destination.FreeBytes(Library) > 0);
    }

    [Fact]
    public void A_film_folder_that_doesnt_exist_yet_is_checked_through_its_library_folder()
    {
        var report = Destination.Check(Path.Combine(Library, "New Film (2020)"), GB);

        Assert.True(report.Reachable);
        Assert.Equal(Path.TrimEndingDirectorySeparator(Library), report.Folder);
        Assert.True(report.BytesFree > 0);
    }

    [Fact]
    public void A_folder_path_ending_in_a_separator_is_fine()
    {
        var report = Destination.Check(_temp + Path.DirectorySeparatorChar, GB);

        Assert.True(report.Reachable);
        Assert.True(report.BytesFree > 0);
    }

    [Fact]
    public void A_library_folder_that_isnt_there_is_unreachable_even_if_folders_above_it_are()
    {
        // As when a NAS share isn't connected: /Volumes is there, but not the share's folders.
        var report = Destination.Check(Path.Combine(_temp, "media", "Movies", "Film (2020)"), GB);

        Assert.False(report.Reachable);
        Assert.Null(report.Folder);
        Assert.Equal(SpaceVerdict.Unknown, report.Space);
    }

    [Fact]
    public void A_folder_that_doesnt_answer_in_time_counts_as_unreachable()
    {
        using var release = new ManualResetEventSlim();
        var timer = Stopwatch.StartNew();

        var report = Destination.Check("/Volumes/media/Movies/Film (2020)", GB, _ => release.Wait(TimeSpan.FromSeconds(30)), _ => 100 * GB,
            TimeSpan.FromMilliseconds(200));
        release.Set();

        Assert.False(report.Reachable);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Plenty_of_room_fits()
    {
        Assert.Equal(SpaceVerdict.Fits, CheckWith(needed: 40 * GB, free: 100 * GB).Space);
    }

    [Fact]
    public void Less_room_than_needed_is_too_small_and_reports_both_numbers()
    {
        var report = CheckWith(needed: 64 * GB, free: 41 * GB);

        Assert.Equal(SpaceVerdict.TooSmall, report.Space);
        Assert.Equal(64 * GB, report.BytesNeeded);
        Assert.Equal(41 * GB, report.BytesFree);
    }

    [Fact]
    public void Room_without_the_safety_margin_is_tight()
    {
        // The margin is 2% of what's needed: 0.8 GB here.
        Assert.Equal(SpaceVerdict.Tight, CheckWith(needed: 40 * GB, free: 40 * GB + 500_000_000).Space);
        Assert.Equal(SpaceVerdict.Fits, CheckWith(needed: 40 * GB, free: 40 * GB + 900_000_000).Space);
    }

    [Fact]
    public void The_safety_margin_is_at_least_500_MB()
    {
        Assert.Equal(500_000_000, Destination.MarginFor(GB));
        Assert.Equal(SpaceVerdict.Tight, CheckWith(needed: GB, free: GB + 300_000_000).Space);
        Assert.Equal(SpaceVerdict.Fits, CheckWith(needed: GB, free: GB + 600_000_000).Space);
    }

    [Fact]
    public void Free_space_that_cant_be_read_is_unknown_but_reachable()
    {
        var report = CheckWith(needed: 40 * GB, free: null);

        Assert.True(report.Reachable);
        Assert.Equal(SpaceVerdict.Unknown, report.Space);
    }

    [Fact]
    public void What_leaving_out_languages_saves_is_taken_off_what_is_needed()
    {
        // 100 minutes with a 640 Kb/s French track: 480 MB saved when only English is kept.
        var film = Build.Title(0, "1:40:00", size: 30 * GB) with
        {
            Tracks =
            [
                new DiscTrack(TrackKind.Video, "", "", "", 0, 0),
                new DiscTrack(TrackKind.Audio, "eng", "English", "TrueHD", 0, 0),
                new DiscTrack(TrackKind.Audio, "fra", "French", "AC3", 640_000, 0),
            ],
        };
        var extra = Build.Title(1, "0:10:00", size: 2 * GB);

        Assert.Equal(32 * GB, Destination.BytesNeeded([film, extra], TrackLanguages.All));
        Assert.Equal(32 * GB - 480_000_000, Destination.BytesNeeded([film, extra], TrackLanguages.Preferred(["eng"])));
    }

    [Fact]
    public void On_Windows_a_UNC_path_reports_its_free_space()
    {
        // DriveInfo doesn't take \\server\share paths. This one goes through the C$ share on this
        // computer, when Windows allows it (GitHub's Windows runner usually does).
        if (!OperatingSystem.IsWindows())
            return;

        var full = Path.GetFullPath(_temp);
        var unc = $@"\\localhost\{full[0]}${full[2..]}";
        if (!Directory.Exists(unc))
            return;

        Assert.True(Destination.FreeBytes(unc) > 0);
        Assert.True(Destination.Check(Path.Combine(unc, "New Film (2020)"), GB).BytesFree > 0);
    }
}
