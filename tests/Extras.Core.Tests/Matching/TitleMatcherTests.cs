using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;

namespace Extras.Core.Tests.Matching;

internal static class Build
{
    public static TimeSpan Length(string text) =>
        Durations.TryParse(text, out var duration) ? duration : throw new ArgumentException(text);

    public static DiscTitle Title(int index, string length, string segments = "", long size = 1_000_000_000, string video = "1920x1080") =>
        new(index, Length(length), 1, size, $"{index:00000}.mpls", segments, $"t{index:00}.mkv", video);

    public static ListedExtra Extra(string title, string length, string? disc = null, int depth = 0, string? parent = null, string? section = null) =>
        new(title, title, Length(length), depth, disc, section, parent);

    public static DiscInfo Disc(params DiscTitle[] titles) => new("Test Disc", "TEST_DISC", "Blu-ray disc", titles);

    public static DvdRelease Release(IEnumerable<ListedExtra> extras, params FilmVersion[] cuts) => new("Test Edition", extras.ToList(), cuts);
}

public class TitleMatcherTests
{
    private static TitleMatch For(MatchResult result, int index) => result.Titles.Single(t => t.Title.Index == index);

    [Fact]
    public void Matches_extras_by_length_and_takes_the_longest_title_as_the_film()
    {
        var disc = Build.Disc(
            Build.Title(0, "2:16:53"),
            Build.Title(1, "0:11:17"),
            Build.Title(2, "0:10:28"),
            Build.Title(3, "0:00:15"));
        var release = Build.Release([Build.Extra("An Ageless Epic", "11:17"), Build.Extra("The Faces of the Vikings", "10:27")]);

        var result = TitleMatcher.Match(disc, release);

        Assert.Equal(TitleRole.Film, For(result, 0).Role);
        Assert.Equal("An Ageless Epic", For(result, 1).Extra!.Title);
        Assert.Equal("The Faces of the Vikings", For(result, 2).Extra!.Title);
        Assert.Equal(TitleRole.Unknown, For(result, 3).Role);
        Assert.False(For(result, 1).Uncertain);
        Assert.Empty(result.NotFound);
        Assert.Equal(2, result.ExtrasFound);
    }

    [Fact]
    public void Lengths_more_than_two_seconds_apart_do_not_match()
    {
        var result = TitleMatcher.Match(
            Build.Disc(Build.Title(0, "0:10:31")),
            Build.Release([Build.Extra("The Faces of the Vikings", "10:27")]));

        Assert.Equal(TitleRole.Unknown, For(result, 0).Role);
        Assert.Equal("The Faces of the Vikings", Assert.Single(result.NotFound).Title);
    }

    [Fact]
    public void Same_length_extras_pair_up_in_order_and_are_flagged()
    {
        var result = TitleMatcher.Match(
            Build.Disc(Build.Title(4, "0:00:33"), Build.Title(5, "0:00:33")),
            Build.Release([Build.Extra("Trailer A", "0:33"), Build.Extra("Trailer B", "0:33")]));

        Assert.Equal("Trailer A", For(result, 4).Extra!.Title);
        Assert.Equal("Trailer B", For(result, 5).Extra!.Title);
        Assert.True(For(result, 4).Uncertain);
        Assert.True(For(result, 5).Uncertain);
    }

    [Fact]
    public void Uses_the_disc_heading_whose_extras_are_on_this_disc()
    {
        var release = Build.Release([
            Build.Extra("On Disc One", "5:00", "DISC ONE"),
            Build.Extra("Also On Disc One", "6:00", "DISC ONE"),
            Build.Extra("Documentary", "20:00", "DISC TWO"),
            Build.Extra("Interviews", "30:00", "DISC TWO"),
        ]);

        var result = TitleMatcher.Match(Build.Disc(Build.Title(0, "0:20:00"), Build.Title(1, "0:30:00")), release);

        Assert.Equal("DISC TWO", result.Disc);
        Assert.Equal(2, result.Listed.Count);
        Assert.Empty(result.NotFound);
    }

    [Fact]
    public void No_film_is_picked_when_dvdcompare_puts_the_film_on_another_disc()
    {
        var release = Build.Release(
            [Build.Extra("Lost Moon documentary", "58:06", "DISC TWO")],
            new FilmVersion("The Film", null, "DISC ONE"));

        var result = TitleMatcher.Match(Build.Disc(Build.Title(0, "0:58:06"), Build.Title(1, "0:48:26")), release);

        Assert.Equal(TitleRole.Extra, For(result, 0).Role);
        Assert.Equal(TitleRole.Unknown, For(result, 1).Role);
        Assert.DoesNotContain(result.Titles, t => t.Role == TitleRole.Film);
    }

    [Fact]
    public void A_play_all_of_scenes_that_were_also_found_is_marked()
    {
        var release = Build.Release([
            Build.Extra("Deleted Scenes", "3:00"),
            Build.Extra("Scene One", "1:00", depth: 1, parent: "Deleted Scenes"),
            Build.Extra("Scene Two", "2:00", depth: 1, parent: "Deleted Scenes"),
        ]);

        var result = TitleMatcher.Match(
            Build.Disc(Build.Title(0, "0:03:00"), Build.Title(1, "0:01:00"), Build.Title(2, "0:02:00")), release);

        Assert.Equal(TitleRole.PlayAll, For(result, 0).Role);
        Assert.Contains("2 items", For(result, 0).Note);
        Assert.Equal(TitleRole.Extra, For(result, 1).Role);
        Assert.Equal(TitleRole.Extra, For(result, 2).Role);
    }

    [Fact]
    public void Cuts_with_running_times_become_the_film_and_its_versions()
    {
        var release = Build.Release([],
            new FilmVersion("Theatrical Cut", Build.Length("1:52:35"), null),
            new FilmVersion("Extended Cut", Build.Length("2:08:10"), null));

        var result = TitleMatcher.Match(Build.Disc(Build.Title(0, "2:08:09"), Build.Title(1, "1:52:36")), release);

        Assert.Equal(TitleRole.Film, For(result, 1).Role);
        Assert.Equal("Theatrical Cut", For(result, 1).Cut!.Label);
        Assert.Equal(TitleRole.Version, For(result, 0).Role);
        Assert.Equal("Extended Cut", For(result, 0).Cut!.Label);
    }

    [Fact]
    public void Another_title_with_the_films_length_is_a_duplicate_and_the_film_is_flagged()
    {
        var result = TitleMatcher.Match(
            Build.Disc(Build.Title(0, "2:16:50"), Build.Title(1, "2:16:53"), Build.Title(2, "0:05:00")),
            Build.Release([]));

        Assert.Equal(TitleRole.Film, For(result, 0).Role);
        Assert.True(For(result, 0).Uncertain);
        Assert.Equal(TitleRole.Duplicate, For(result, 1).Role);
        Assert.Equal(TitleRole.Unknown, For(result, 2).Role);
    }

    [Fact]
    public void A_title_made_of_other_titles_segments_is_a_play_all()
    {
        var result = TitleMatcher.Match(
            Build.Disc(
                Build.Title(0, "2:00:00", "1-20"),
                Build.Title(1, "0:05:00", "21"),
                Build.Title(2, "0:06:00", "22"),
                Build.Title(3, "0:11:00", "21,22")),
            Build.Release([]));

        Assert.Equal(TitleRole.Film, For(result, 0).Role);
        Assert.Equal(TitleRole.PlayAll, For(result, 3).Role);
        Assert.Equal(TitleRole.Unknown, For(result, 1).Role);
    }

    [Fact]
    public void A_short_disc_has_no_film()
    {
        var result = TitleMatcher.Match(Build.Disc(Build.Title(0, "0:25:00"), Build.Title(1, "0:05:00")), Build.Release([]));

        Assert.All(result.Titles, t => Assert.Equal(TitleRole.Unknown, t.Role));
    }
}
