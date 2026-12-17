using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.TheDiscDb;

namespace Extras.Core.Tests.Matching;

/// <summary>The matchers' tolerance comes from settings.json; without one they use two seconds.</summary>
public class ToleranceTests
{
    [Fact]
    public void A_wider_tolerance_matches_lengths_further_apart()
    {
        var disc = Build.Disc(Build.Title(0, "0:10:31"));
        var release = Build.Release([Build.Extra("The Faces of the Vikings", "10:27")]);

        Assert.Single(TitleMatcher.Match(disc, release).NotFound);
        Assert.Empty(TitleMatcher.Match(disc, release, TimeSpan.FromSeconds(5)).NotFound);
    }

    [Fact]
    public void A_narrower_tolerance_matches_fewer()
    {
        var disc = Build.Disc(Build.Title(0, "0:10:29"));
        var release = Build.Release([Build.Extra("The Faces of the Vikings", "10:27")]);

        Assert.Empty(TitleMatcher.Match(disc, release).NotFound);
        Assert.Single(TitleMatcher.Match(disc, release, TimeSpan.FromSeconds(1)).NotFound);
    }

    [Fact]
    public void TheDiscDB_pairing_takes_the_tolerance_too()
    {
        DiscTitle[] titles = [new(0, Build.Length("0:12:04"), 1, 100, "00101.mpls", "", "t00.mkv", "1920x1080")];
        KnownTitle[] known = [new(0, "00101.mpls", "", Build.Length("0:12:00"), 200, KnownTitle.ExtraType, "Making the Film", null, null)];

        Assert.Empty(TheDiscDbMatcher.Pair(titles, known));
        Assert.Single(TheDiscDbMatcher.Pair(titles, known, TimeSpan.FromSeconds(5)));
    }
}
