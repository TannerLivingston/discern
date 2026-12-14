using Extras.Core.MakeMkv;

namespace Extras.Core.Tests.MakeMkv;

public class RobotLineParserTests
{
    [Fact]
    public void Splits_fields_and_unquotes_strings()
    {
        var line = RobotLineParser.Parse("""TINFO:3,9,0,"0:12:28" """.TrimEnd())!;

        Assert.Equal("TINFO", line.Kind);
        Assert.Equal(["3", "9", "0", "0:12:28"], line.Fields);
        Assert.Equal(3, line.Int(0));
    }

    [Fact]
    public void Keeps_commas_and_escaped_quotes_inside_strings()
    {
        var line = RobotLineParser.Parse("""MSG:2010,0,1,"Optical drive \"BD-RE, BU40N\" opened.","x" """.TrimEnd())!;

        Assert.Equal("Optical drive \"BD-RE, BU40N\" opened.", line.Text(3));
        Assert.Equal("x", line.Text(4));
    }

    [Fact]
    public void Keeps_empty_fields()
    {
        var line = RobotLineParser.Parse("""DRV:1,256,999,0,"","","" """.TrimEnd())!;

        Assert.Equal(7, line.Fields.Count);
        Assert.Equal("", line.Text(6));
        Assert.Equal("", line.Text(99));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Use: makemkvcon [switches] Command [Parameters]")]
    [InlineData("  info <source>")]
    public void Ignores_lines_that_are_not_robot_output(string? text)
    {
        Assert.Null(RobotLineParser.Parse(text));
    }
}

public class MakeMkvClientTests
{
    [Fact]
    public async Task Lists_the_real_drive_from_a_recording()
    {
        var fake = new FakeMakeMkv { Reply = _ => FakeMakeMkv.RealDriveListNoDisc };

        var drives = await new MakeMkvClient(fake).GetDrivesAsync(CancellationToken.None);

        var drive = Assert.Single(drives);
        Assert.Equal(0, drive.Index);
        Assert.Equal(DriveState.Empty, drive.State);
        Assert.False(drive.HasDisc);
        Assert.Equal("HL-DT-ST BD-RE BU40N", drive.ShortName);
    }

    [Fact]
    public async Task Finds_an_inserted_disc_and_its_label()
    {
        var fake = new FakeMakeMkv { Reply = _ => FakeMakeMkv.DriveListWithDisc };

        var drive = Assert.Single(await new MakeMkvClient(fake).GetDrivesAsync(CancellationToken.None));

        Assert.True(drive.HasDisc);
        Assert.Equal("APOLLO_13", drive.DiscName);
        Assert.Equal("/dev/rdisk4", drive.DevicePath);
    }

    [Fact]
    public async Task An_outdated_MakeMKV_is_reported_when_no_drives_come_back()
    {
        var fake = new FakeMakeMkv
        {
            Reply = _ => ["""MSG:5021,260,0,"This application version is too old. Please download the latest version at http://www.makemkv.com/ or enter a registration key to continue using the current version.","x" """.TrimEnd()],
        };

        var error = await Assert.ThrowsAsync<MakeMkvException>(() => new MakeMkvClient(fake).GetDrivesAsync(CancellationToken.None));

        Assert.Contains("too old", error.Message);
        Assert.Contains("makemkv.com", error.Message);
    }

    [Fact]
    public async Task Reads_titles_from_a_scan()
    {
        var fake = new FakeMakeMkv
        {
            Reply = _ => FakeMakeMkv.Scan(
                (0, "2:20:14", "1-12", "6400000000"),
                (1, "0:11:40", "13", "500000000")),
        };
        var progress = new List<double>();

        var scan = await new MakeMkvClient(fake).ScanAsync(0, new Recorder<double>(progress), CancellationToken.None);

        Assert.Equal("Apollo 13", scan.Disc.Name);
        Assert.Equal("APOLLO_13", scan.Disc.VolumeLabel);
        Assert.Equal("DVD disc", scan.Disc.Type);
        Assert.Equal(2, scan.Disc.Titles.Count);

        var film = scan.Disc.Titles[0];
        Assert.Equal(new TimeSpan(2, 20, 14), film.Duration);
        Assert.Equal(12, film.Chapters);
        Assert.Equal(6_400_000_000, film.SizeBytes);
        Assert.Equal("1-12", film.Segments);
        Assert.Equal(Enumerable.Range(1, 12), film.SegmentNumbers.Order());
        Assert.Equal("480p", film.Resolution);
        Assert.Equal(1.0, progress[^1]);
    }

    [Fact]
    public async Task Scan_and_rip_use_the_same_minimum_length_so_titles_keep_their_numbers()
    {
        var fake = new FakeMakeMkv
        {
            Reply = args => args.Contains("info") ? FakeMakeMkv.Scan((0, "0:11:40", "1", "1")) : FakeMakeMkv.RipSucceeded,
        };
        var client = new MakeMkvClient(fake, minLengthSeconds: 15);

        await client.ScanAsync(2, null, CancellationToken.None);
        await client.RipTitleAsync(2, 0, "/somewhere", null, CancellationToken.None);

        Assert.Equal(["-r", "--progress=-same", "--minlength=15", "info", "disc:2"], fake.Calls[0]);
        Assert.Equal(["-r", "--progress=-same", "--minlength=15", "mkv", "disc:2", "0", "/somewhere"], fake.Calls[1]);
    }

    [Fact]
    public async Task A_scan_that_cannot_open_the_disc_explains_what_to_do()
    {
        var fake = new FakeMakeMkv
        {
            Reply = _ => ["""MSG:5010,0,0,"Failed to open disc","Failed to open disc" """.TrimEnd(), "TCOUNT:0"],
        };

        var error = await Assert.ThrowsAsync<MakeMkvException>(() => new MakeMkvClient(fake).ScanAsync(0, null, CancellationToken.None));

        Assert.Contains("Failed to open disc", error.Message);
        Assert.Contains("quit it", error.Message);
        Assert.NotEmpty(error.Output);
    }

    [Fact]
    public async Task A_finished_rip_reports_one_title_saved_and_its_progress()
    {
        var fake = new FakeMakeMkv { Reply = _ => FakeMakeMkv.RipSucceeded };
        var progress = new List<RipProgress>();

        var result = await new MakeMkvClient(fake).RipTitleAsync(0, 3, "/x", new Recorder<RipProgress>(progress), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(1, result.TitlesSaved);
        Assert.Equal(1.0, progress[^1].Fraction);
        Assert.Equal("Saving to MKV file", progress[^1].Stage);
    }

    [Fact]
    public async Task A_failed_rip_is_explained_from_MakeMKVs_messages()
    {
        var fake = new FakeMakeMkv { Reply = _ => FakeMakeMkv.RipFailed };

        var result = await new MakeMkvClient(fake).RipTitleAsync(0, 3, "/x", null, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.TitlesFailed);
        Assert.Contains("MEDIUM ERROR", MakeMkvClient.ExplainFailure(result));
    }

    [Theory]
    [InlineData("THE_NORTHMAN", "The Northman")]
    [InlineData("APOLLO_13_DISC_1", "Apollo 13")]
    [InlineData("STAR_WARS_EPISODE_IV_BD", "Star Wars Episode Iv")]
    [InlineData("Alien (Director's Cut)", "Alien (Director's Cut)")]
    [InlineData("DVD_VIDEO", "Video")]
    [InlineData("D1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Turns_a_disc_label_into_search_text(string? label, string? expected)
    {
        Assert.Equal(expected, DiscLabel.ToSearchText(label));
    }

    private sealed class Recorder<T>(List<T> values) : IProgress<T>
    {
        public void Report(T value) => values.Add(value);
    }
}
