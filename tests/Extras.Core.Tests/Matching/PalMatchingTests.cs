using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Tests.MakeMkv;

namespace Extras.Core.Tests.Matching;

/// <summary>
/// PAL discs run film at 25 frames a second instead of 23.976, so each title is about 4% shorter
/// than the film or NTSC running times dvdcompare often lists. Made-up titles and times.
/// </summary>
public class PalMatchingTests
{
    private static DiscTitle Pal(DiscTitle title) => title with { VideoSize = "720x576", FrameRate = 25 };

    private static DiscTitle Ntsc(DiscTitle title) => title with { VideoSize = "720x480", FrameRate = 29.97 };

    private static DiscInfo PalDisc(params DiscTitle[] titles) => new("Test Disc", "TEST_DISC", "DVD disc", titles.Select(Pal).ToList());

    private static TitleMatch For(MatchResult result, int index) => result.Titles.Single(t => t.Title.Index == index);

    [Fact]
    public void A_PAL_disc_matches_an_edition_listed_with_NTSC_times()
    {
        // 2:00:00, 10:27, 19:11 and 0:33 at PAL speed.
        var disc = PalDisc(
            Build.Title(0, "1:55:05"),
            Build.Title(1, "0:10:01"),
            Build.Title(2, "0:19:11"),
            Build.Title(3, "0:00:32"));
        var release = Build.Release([
            Build.Extra("Making the Example", "10:27"),
            Build.Extra("Interview with the Director", "20:00"),
            Build.Extra("Theatrical Trailer", "0:33"),
        ]);

        var result = TitleMatcher.Match(disc, release);

        Assert.True(result.PalAdjusted);
        Assert.Equal(3, result.ExtrasFound);
        Assert.Empty(result.NotFound);
        Assert.Equal(TitleRole.Film, For(result, 0).Role);
        Assert.Equal("Making the Example", For(result, 1).Extra!.Title);
        Assert.Equal("Interview with the Director", For(result, 2).Extra!.Title);
        Assert.Equal("Theatrical Trailer", For(result, 3).Extra!.Title);
    }

    [Fact]
    public void Editions_are_ranked_by_extras_found_at_PAL_speed()
    {
        var disc = PalDisc(Build.Title(0, "1:55:05"), Build.Title(1, "0:10:01"), Build.Title(2, "0:19:11"));
        var ntscTimes = Build.Release([Build.Extra("Making the Example", "10:27"), Build.Extra("Interview with the Director", "20:00")]);
        var otherEdition = Build.Release([Build.Extra("Theatrical Trailer", "2:10")]);

        Assert.Equal(2, TitleMatcher.Match(disc, ntscTimes).ExtrasFound);
        Assert.Equal(0, TitleMatcher.Match(disc, otherEdition).ExtrasFound);
    }

    [Fact]
    public void An_edition_listed_with_PAL_times_is_not_shortened()
    {
        var disc = PalDisc(Build.Title(0, "1:55:05"), Build.Title(1, "0:10:01"), Build.Title(2, "0:00:32"));
        var release = Build.Release([Build.Extra("Making the Example", "10:01"), Build.Extra("Theatrical Trailer", "0:32")]);

        var result = TitleMatcher.Match(disc, release);

        Assert.False(result.PalAdjusted);
        Assert.Equal(2, result.ExtrasFound);
        Assert.Equal("Making the Example", For(result, 1).Extra!.Title);
    }

    [Fact]
    public void An_NTSC_disc_is_never_shortened()
    {
        var disc = new DiscInfo("Test Disc", "TEST_DISC", "DVD disc",
            [Ntsc(Build.Title(0, "1:55:05")), Ntsc(Build.Title(1, "0:10:01"))]);
        var release = Build.Release([Build.Extra("Making the Example", "10:27")]);

        var result = TitleMatcher.Match(disc, release);

        Assert.False(result.PalAdjusted);
        Assert.Equal(TitleRole.Unknown, For(result, 1).Role);
        Assert.Single(result.NotFound);
    }

    [Fact]
    public void Cuts_with_running_times_are_found_at_PAL_speed()
    {
        // 1:52:35 and 2:08:10 at PAL speed; no extras listed, so the cuts decide.
        var disc = PalDisc(Build.Title(0, "2:02:55"), Build.Title(1, "1:47:58"));
        var release = Build.Release([],
            new FilmVersion("Theatrical Cut", Build.Length("1:52:35"), null),
            new FilmVersion("Extended Cut", Build.Length("2:08:10"), null));

        var result = TitleMatcher.Match(disc, release);

        Assert.True(result.PalAdjusted);
        Assert.Equal(TitleRole.Film, For(result, 1).Role);
        Assert.Equal("Theatrical Cut", For(result, 1).Cut!.Label);
        Assert.Equal(TitleRole.Version, For(result, 0).Role);
        Assert.Equal("Extended Cut", For(result, 0).Cut!.Label);
    }

    [Fact]
    public void A_long_extra_matches_at_PAL_speed_even_from_a_24_fps_master()
    {
        // 1:00:00 sped up from 24 fps (not 23.976) runs 57:36, 3.5 s off the usual PAL time.
        var disc = PalDisc(Build.Title(0, "1:55:05"), Build.Title(1, "0:57:36"));
        var release = Build.Release([Build.Extra("Documentary", "1:00:00")]);

        var result = TitleMatcher.Match(disc, release);

        Assert.True(result.PalAdjusted);
        Assert.Equal("Documentary", For(result, 1).Extra!.Title);
    }

    [Fact]
    public void Short_extras_at_PAL_speed_keep_a_tight_tolerance()
    {
        // 4:47.7 expected; 4:52 is too far off to be the same extra.
        var disc = PalDisc(Build.Title(0, "1:55:05"), Build.Title(1, "0:04:52"));
        var release = Build.Release([Build.Extra("Teaser", "5:00")]);

        var result = TitleMatcher.Match(disc, release);

        Assert.Equal(TitleRole.Unknown, For(result, 1).Role);
    }
}

public class PalDiscTests
{
    [Fact]
    public void Video_at_25_frames_a_second_is_PAL()
    {
        var disc = Build.Disc(Build.Title(0, "1:55:00") with { FrameRate = 25 }, Build.Title(1, "0:10:00") with { FrameRate = 25 });

        Assert.True(disc.IsPal);
    }

    [Fact]
    public void A_576_line_picture_is_PAL_when_the_frame_rate_is_unknown()
    {
        var disc = Build.Disc(Build.Title(0, "1:55:00", video: "720x576"));

        Assert.True(disc.IsPal);
    }

    [Fact]
    public void A_few_25_fps_featurettes_on_a_24_fps_disc_dont_make_it_PAL()
    {
        var disc = Build.Disc(
            Build.Title(0, "2:00:00") with { FrameRate = 23.976 },
            Build.Title(1, "0:10:00") with { FrameRate = 25 },
            Build.Title(2, "0:12:00") with { FrameRate = 25 });

        Assert.False(disc.IsPal);
    }

    [Fact]
    public void NTSC_and_unknown_video_are_not_PAL()
    {
        Assert.False(Build.Disc(Build.Title(0, "1:55:00", video: "720x480")).IsPal);
        Assert.False(Build.Disc(Build.Title(0, "1:55:00") with { VideoSize = null }).IsPal);
    }

    [Fact]
    public async Task A_scan_reads_each_titles_frame_rate()
    {
        var lines = FakeMakeMkv.Scan((0, "1:55:05", "1-12", "4000000000"), (1, "0:10:01", "13", "300000000"))
            .Select(line => line.Replace("\"720x480\"", "\"720x576\""))
            .Concat(["""SINFO:0,0,21,0,"25" """.TrimEnd(), """SINFO:1,0,21,0,"25" """.TrimEnd()]);

        var scan = await new MakeMkvClient(new FakeMakeMkv { Reply = _ => lines }).ScanAsync(0, null, CancellationToken.None);

        Assert.All(scan.Disc.Titles, t => Assert.Equal(25, t.FrameRate));
        Assert.True(scan.Disc.IsPal);
    }

    [Fact]
    public async Task A_real_4K_disc_at_film_speed_is_not_PAL()
    {
        var lines = await File.ReadAllLinesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "et-4k-scan.txt"));

        var scan = await new MakeMkvClient(new FakeMakeMkv { Reply = _ => lines }).ScanAsync(0, null, CancellationToken.None);

        Assert.Equal(23.976, scan.Disc.Titles[0].FrameRate);
        Assert.False(scan.Disc.IsPal);
    }

    [Theory]
    [InlineData("25", 25)]
    [InlineData("23.976 (24000/1001)", 23.976)]
    [InlineData("29.97 (30000/1001)", 29.97)]
    [InlineData("50", 50)]
    public void Reads_MakeMKVs_frame_rates(string text, double expected)
    {
        Assert.Equal(expected, DiscTitle.ParseFrameRate(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    public void An_unreadable_frame_rate_is_unknown(string text)
    {
        Assert.Null(DiscTitle.ParseFrameRate(text));
    }
}
