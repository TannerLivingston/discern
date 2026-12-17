using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Planning;

namespace Extras.Core.Tests.Matching;

/// <summary>
/// Discs that author several listed extras (usually deleted scenes) as one title. Made-up titles
/// and times.
/// </summary>
public class GroupedScenesTests
{
    private static TitleMatch For(MatchResult result, int index) => result.Titles.Single(t => t.Title.Index == index);

    private static ListedExtra Scene(string title, string length, string parent = "Deleted Scenes") =>
        Build.Extra(title, length, depth: 2, parent: parent);

    /// <summary>Six scenes, 10:00 in all, under a heading whose own time (with an introduction) is longer.</summary>
    private static List<ListedExtra> SixScenes() =>
    [
        Build.Extra("Deleted Scenes", "12:30", depth: 1),
        Scene("Scene at the Harbour", "1:10"),
        Scene("The Long Road", "2:05"),
        Scene("A Quiet Supper", "1:45"),
        Scene("Market Day", "1:20"),
        Scene("Alternate Ending", "2:30"),
        Scene("The Last Letter", "1:10"),
    ];

    [Fact]
    public void A_title_as_long_as_the_scenes_under_a_heading_is_named_after_the_heading()
    {
        var release = Build.Release([.. SixScenes(), Build.Extra("Making the Example", "15:00", depth: 1)]);
        var disc = Build.Disc(Build.Title(0, "1:50:00"), Build.Title(1, "0:10:03"), Build.Title(2, "0:15:00"));

        var result = TitleMatcher.Match(disc, release);

        var grouped = For(result, 1);
        Assert.Equal(TitleRole.Extra, grouped.Role);
        Assert.Equal("Deleted Scenes", grouped.Extra!.Title);
        Assert.Equal(6, grouped.Holds.Count);
        Assert.Equal("Holds the 6 deleted scenes listed under it, as one file.", grouped.Note);
        Assert.Empty(result.NotFound);
        Assert.Equal(8, result.ExtrasFound);

        var plan = RipPlan.Create(result, "/library/Example (2001)");
        var planned = plan.Titles.Single(t => t.Title.Index == 1);
        Assert.True(planned.Ticked);
        Assert.Equal(ExtraKind.DeletedScenes, planned.Kind);
    }

    [Fact]
    public void Two_titles_can_each_hold_a_run_of_the_scenes()
    {
        var release = Build.Release([
            Build.Extra("Deleted Scenes", "11:40", depth: 1),
            Scene("Scene One", "1:10"),
            Scene("Scene Two", "2:25"),
            Scene("Scene Three", "3:50"),
            Scene("Scene Four", "4:05"),
        ]);
        var disc = Build.Disc(Build.Title(0, "1:50:00"), Build.Title(1, "0:03:36"), Build.Title(2, "0:07:54"));

        var result = TitleMatcher.Match(disc, release);

        Assert.Equal(["Scene One", "Scene Two"], For(result, 1).Holds.Select(e => e.Title));
        Assert.Equal(["Scene Three", "Scene Four"], For(result, 2).Holds.Select(e => e.Title));
        Assert.Equal("Holds 2 of the 4 deleted scenes listed under it (Scene One to Scene Two), as one file.", For(result, 1).Note);
        Assert.Empty(result.NotFound);
    }

    [Fact]
    public void A_title_that_is_also_a_single_extra_is_named_as_that_extra()
    {
        var release = Build.Release([
            Build.Extra("Theatrical Trailer", "3:00", depth: 1),
            Build.Extra("Deleted Scenes", "3:20", depth: 1),
            Scene("Scene One", "1:00"),
            Scene("Scene Two", "2:00"),
        ]);
        var disc = Build.Disc(Build.Title(0, "1:50:00"), Build.Title(1, "0:03:00"));

        var result = TitleMatcher.Match(disc, release);

        Assert.Equal("Theatrical Trailer", For(result, 1).Extra!.Title);
        Assert.Empty(For(result, 1).Holds);
        Assert.Equal(["Deleted Scenes", "Scene One", "Scene Two"], result.NotFound.Select(e => e.Title));
    }

    [Fact]
    public void A_title_as_long_as_scenes_that_were_found_on_their_own_is_a_play_all()
    {
        var release = Build.Release([
            Build.Extra("Deleted Scenes", "3:20", depth: 1),
            Scene("Scene One", "1:00"),
            Scene("Scene Two", "2:00"),
        ]);
        var disc = Build.Disc(Build.Title(0, "1:50:00"), Build.Title(1, "0:01:00"), Build.Title(2, "0:02:00"), Build.Title(3, "0:03:01"));

        var result = TitleMatcher.Match(disc, release);

        Assert.Equal(TitleRole.PlayAll, For(result, 3).Role);
        Assert.Equal("Plays the 2 items listed under it, which were also found on their own.", For(result, 3).Note);
        Assert.Empty(For(result, 3).Holds);
        Assert.Equal("Scene One", For(result, 1).Extra!.Title);
        Assert.Equal("Scene Two", For(result, 2).Extra!.Title);
        Assert.False(RipPlan.Create(result, "/library/Example (2001)").Titles.Single(t => t.Title.Index == 3).Ticked);
    }

    [Fact]
    public void A_play_all_matching_the_headings_own_time_is_still_marked()
    {
        var release = Build.Release([
            Build.Extra("Deleted Scenes", "3:00", depth: 1),
            Scene("Scene One", "1:00"),
            Scene("Scene Two", "2:00"),
        ]);
        var disc = Build.Disc(Build.Title(0, "0:03:00"), Build.Title(1, "0:01:00"), Build.Title(2, "0:02:00"));

        var result = TitleMatcher.Match(disc, release);

        Assert.Equal(TitleRole.PlayAll, For(result, 0).Role);
        Assert.Empty(For(result, 0).Holds);
        Assert.Equal(TitleRole.Extra, For(result, 1).Role);
    }

    [Fact]
    public void A_title_matching_the_headings_own_time_holds_scenes_not_found_on_their_own()
    {
        var release = Build.Release([
            Build.Extra("Deleted Scenes", "3:00", depth: 1),
            Scene("Scene One", "1:00"),
            Scene("Scene Two", "2:00"),
        ]);
        var disc = Build.Disc(Build.Title(0, "1:50:00"), Build.Title(1, "0:03:00"));

        var result = TitleMatcher.Match(disc, release);

        Assert.Equal(TitleRole.Extra, For(result, 1).Role);
        Assert.Equal("Deleted Scenes", For(result, 1).Extra!.Title);
        Assert.Equal(2, For(result, 1).Holds.Count);
        Assert.Contains("Holds the 2 deleted scenes", For(result, 1).Note);
        Assert.Empty(result.NotFound);
    }

    [Fact]
    public void The_allowed_difference_grows_with_the_number_of_scenes_up_to_a_limit()
    {
        var eight = new List<ListedExtra> { Build.Extra("Extended Scenes", "9:00", depth: 1) };
        eight.AddRange(Enumerable.Range(1, 8).Select(n => Scene($"Scene {n}", "1:00", "Extended Scenes")));
        var two = new List<ListedExtra>
        {
            Build.Extra("Deleted Scenes", "3:00", depth: 1),
            Scene("Scene A", "1:00"),
            Scene("Scene B", "1:00"),
        };

        // Eight scenes, 8:00 in all: 8 s off is allowed, 9 s isn't. Two scenes, 2:00: 4 s isn't.
        Assert.Equal(8, For(TitleMatcher.Match(Build.Disc(Build.Title(0, "0:08:08")), Build.Release(eight)), 0).Holds.Count);
        Assert.Equal(TitleRole.Unknown, For(TitleMatcher.Match(Build.Disc(Build.Title(0, "0:08:09")), Build.Release(eight)), 0).Role);
        Assert.Equal(2, For(TitleMatcher.Match(Build.Disc(Build.Title(0, "0:02:03")), Build.Release(two)), 0).Holds.Count);
        Assert.Equal(TitleRole.Unknown, For(TitleMatcher.Match(Build.Disc(Build.Title(0, "0:02:04")), Build.Release(two)), 0).Role);
    }

    [Fact]
    public void Scenes_under_a_heading_other_than_deleted_scenes_say_items()
    {
        var release = Build.Release([
            Build.Extra("Storyboards", "5:00", depth: 1),
            Scene("The Chase", "1:00", "Storyboards"),
            Scene("The Escape", "2:00", "Storyboards"),
        ]);

        var result = TitleMatcher.Match(Build.Disc(Build.Title(0, "0:03:01")), release);

        Assert.Equal("Holds the 2 items listed under it, as one file.", For(result, 0).Note);
    }

    [Fact]
    public void The_film_is_never_taken_for_a_group()
    {
        var release = Build.Release([
            Build.Extra("Episodes", "2:10:00", depth: 1),
            Scene("Part One", "1:00:00", "Episodes"),
            Scene("Part Two", "1:00:00", "Episodes"),
        ]);

        var result = TitleMatcher.Match(Build.Disc(Build.Title(0, "2:00:00"), Build.Title(1, "0:05:00")), release);

        Assert.Equal(TitleRole.Film, For(result, 0).Role);
        Assert.Empty(For(result, 0).Holds);
    }
}
