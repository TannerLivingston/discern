using Extras.Core.Matching;
using Extras.Core.Planning;
using Extras.Core.Ripping;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Ripping;

public class RipTallyTests
{
    private readonly RipPlan _plan = RipPlan.Create(
        TitleMatcher.Match(
            Build.Disc(Build.Title(0, "2:20:14"), Build.Title(3, "0:11:40"), Build.Title(4, "0:02:30"), Build.Title(5, "0:05:10")),
            Build.Release([Build.Extra("20 Years Later", "11:40"), Build.Extra("Trailer", "2:30"), Build.Extra("Deleted Scene", "5:10")])),
        "/Volumes/media/Movies/Apollo 13 (1995)");

    private PlannedTitle Title(int index) => _plan.Titles.Single(t => t.Title.Index == index);

    private RipTally Tally() => new(_plan.Titles.OrderBy(t => t.Title.Index).ToList());

    private static RipOutcome Saved(PlannedTitle title) => new(title, RipOutcomeKind.Saved, $"/saved/{title.Title.Index}.mkv", null);

    private static RipOutcome Failed(PlannedTitle title, string why = "MakeMKV couldn't write the file.") => new(title, RipOutcomeKind.Failed, null, why);

    [Fact]
    public void Only_failed_titles_are_tried_again_in_disc_order()
    {
        var tally = Tally();
        tally.Record(Failed(Title(5)));
        tally.Record(Saved(Title(0)));
        tally.Record(Failed(Title(3)));
        tally.Record(new RipOutcome(Title(4), RipOutcomeKind.SavedForChecking, "/saved/other.mkv", "Length didn't match."));

        Assert.Equal([3, 5], tally.Failed.Select(t => t.Title.Index));
        Assert.Equal(2, tally.SavedCount);
    }

    [Fact]
    public void A_title_saved_on_a_retry_counts_as_saved()
    {
        var tally = Tally();
        tally.Record(Saved(Title(0)));
        tally.Record(Failed(Title(3)));

        tally.Record(Saved(Title(3)));

        Assert.Empty(tally.Failed);
        Assert.Equal(2, tally.SavedCount);
        Assert.Equal(RipOutcomeKind.Saved, tally.OutcomeOf(Title(3))!.Kind);
        Assert.Equal([0, 3], tally.Outcomes.Select(o => o.Title.Title.Index));
    }

    [Fact]
    public void A_retry_that_fails_again_keeps_the_newest_reason()
    {
        var tally = Tally();
        tally.Record(Failed(Title(3), "first"));

        tally.Record(Failed(Title(3), "second"));

        Assert.Equal("second", tally.OutcomeOf(Title(3))!.Message);
        Assert.Single(tally.Outcomes);
    }

    [Fact]
    public void Skipped_titles_arent_failures_and_arent_tried_again()
    {
        var tally = Tally();
        tally.Record(Saved(Title(0)));

        tally.Skip(Title(3));

        Assert.True(tally.WasSkipped(Title(3)));
        Assert.Null(tally.OutcomeOf(Title(3)));
        Assert.Empty(tally.Failed);
    }

    [Fact]
    public void Skipping_a_failed_title_while_trying_it_again_leaves_it_failed()
    {
        var tally = Tally();
        tally.Record(Failed(Title(3)));

        tally.Skip(Title(3));

        Assert.False(tally.WasSkipped(Title(3)));
        Assert.Equal([3], tally.Failed.Select(t => t.Title.Index));
    }

    [Fact]
    public void Titles_not_reached_are_neither_saved_failed_nor_skipped()
    {
        var tally = Tally();
        tally.Record(Saved(Title(0)));

        Assert.Null(tally.OutcomeOf(Title(5)));
        Assert.False(tally.WasSkipped(Title(5)));
        Assert.Empty(tally.Failed);
        Assert.Equal(1, tally.SavedCount);
    }
}
