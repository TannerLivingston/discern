using Extras.Core.Matching;
using Extras.Core.DvdCompare;
using Extras.Core.Output;

namespace Extras.Core.Tests.Output;

public class JellyfinLayoutTests
{
    [Theory]
    [InlineData("Deleted and Extended Scenes", ExtraKind.DeletedScenes)]
    [InlineData("Extended Scene: The Battle", ExtraKind.DeletedScenes)]
    [InlineData("Alternate Ending", ExtraKind.DeletedScenes)]
    [InlineData("Theatrical Trailer", ExtraKind.Trailers)]
    [InlineData("Teaser", ExtraKind.Trailers)]
    [InlineData("TV Spots", ExtraKind.Trailers)]
    [InlineData("Interview with the Director", ExtraKind.Interviews)]
    [InlineData("In Conversation: Cast and Crew", ExtraKind.Interviews)]
    [InlineData("Q&A at the Premiere", ExtraKind.Interviews)]
    [InlineData("The Making of the Example", ExtraKind.BehindTheScenes)]
    [InlineData("Making the Example", ExtraKind.BehindTheScenes)]
    [InlineData("Behind-the-Scenes Footage", ExtraKind.BehindTheScenes)]
    [InlineData("On the Set", ExtraKind.BehindTheScenes)]
    [InlineData("Gag Reel", ExtraKind.BehindTheScenes)]
    [InlineData("Animated Short: The Prequel", ExtraKind.Shorts)]
    [InlineData("Short Film", ExtraKind.Shorts)]
    [InlineData("Festival Clip", ExtraKind.Clips)]
    [InlineData("\"An Ageless Epic\" featurette", ExtraKind.Featurettes)]
    [InlineData("Storyboard Comparison", ExtraKind.Featurettes)]
    [InlineData("Scene Breakdown", ExtraKind.Featurettes)]
    public void Suggests_a_kind_from_the_title(string rawTitle, ExtraKind expected)
    {
        Assert.Equal(expected, JellyfinLayout.Classify(Extra(rawTitle)));
    }

    [Fact]
    public void Nested_items_follow_their_heading()
    {
        var scene = Extra("Vikings Hide Their Ships", parent: "Deleted and Extended Scenes");

        Assert.Equal(ExtraKind.DeletedScenes, JellyfinLayout.Classify(scene));
    }

    [Fact]
    public void An_items_own_title_beats_its_heading()
    {
        var interview = Extra("Interview with the Composer", parent: "Behind the Scenes");

        Assert.Equal(ExtraKind.Interviews, JellyfinLayout.Classify(interview));
    }

    [Fact]
    public void Section_headings_are_used_last()
    {
        var item = Extra("The Harbour", section: "Deleted Scenes");

        Assert.Equal(ExtraKind.DeletedScenes, JellyfinLayout.Classify(item));
    }

    [Fact]
    public void Startup_trailers_for_other_films_go_in_other()
    {
        var trailer = Extra("Another Film Trailer", section: "Start-up Trailers");

        Assert.Equal(ExtraKind.Other, JellyfinLayout.Classify(trailer));
    }

    [Fact]
    public void A_kind_the_source_gives_beats_the_title()
    {
        // TheDiscDB marks this a trailer, though the title reads like a making-of.
        var trailer = Extra("The Making of a Trailer") with { Kind = ExtraKind.Trailers };

        Assert.Equal(ExtraKind.Trailers, JellyfinLayout.Classify(trailer));
    }

    [Fact]
    public void Folder_names_match_jellyfins_naming_rules()
    {
        // From Jellyfin's Emby.Naming/Common/NamingOptions.cs (VideoExtraRules, DirectoryName).
        Assert.Equal(
            ["behind the scenes", "deleted scenes", "featurettes", "interviews", "scenes", "shorts", "trailers", "clips", "other"],
            JellyfinLayout.AllKinds.Select(JellyfinLayout.FolderName));
    }

    private static ListedExtra Extra(string rawTitle, string? parent = null, string? section = null) =>
        new(rawTitle, rawTitle, TimeSpan.FromMinutes(3), parent is null ? 1 : 2, "DISC ONE", section, parent);
}
