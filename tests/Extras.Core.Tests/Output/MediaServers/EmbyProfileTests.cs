using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Tests.Output.MediaServers;

/// <summary>
/// Emby's rules, from its movie naming guide (emby.media/support/articles/Movie-Naming.html,
/// checked 2026-12-15): extras folders "extras", "specials", "shorts", "scenes", "featurettes",
/// "behind the scenes", "deleted scenes", "interviews" and "trailers", one level deep; versions
/// named "&lt;folder&gt; - label" in the film's folder.
/// </summary>
public class EmbyProfileTests
{
    private static readonly MediaServerProfile Emby = MediaServerProfile.Emby;

    private static readonly string Folder = Path.Combine("Movies", "Home Alone (1990)");

    private static string In(params string[] parts) => Path.Combine([Folder, .. parts]);

    [Fact]
    public void Folder_names_are_ones_embys_naming_guide_lists()
    {
        Assert.Equal(
            ["behind the scenes", "deleted scenes", "featurettes", "interviews", "scenes", "shorts", "trailers", "extras"],
            Emby.Kinds.Select(Emby.ExtrasFolder));
    }

    [Fact]
    public void Clips_go_in_scenes_and_other_extras_in_the_plain_extras_folder()
    {
        // Emby has no clips or other folder.
        Assert.Equal("scenes", Emby.ExtrasFolder(ExtraKind.Clips));
        Assert.Equal("extras", Emby.ExtrasFolder(ExtraKind.Other));
        Assert.DoesNotContain(ExtraKind.Clips, Emby.Kinds);
    }

    [Fact]
    public void Lays_out_a_film_like_the_guides_example()
    {
        // The guide's example: Home Alone (1990).mkv with extras, behind the scenes and interviews folders.
        var layout = new MovieLayout(Folder, Emby);

        Assert.Equal(In("Home Alone (1990).mkv"), layout.MainFeature());
        Assert.Equal(In("behind the scenes", "video1.mkv"), layout.Extra("video1", ExtraKind.BehindTheScenes));
        Assert.Equal(In("interviews", "video1.mkv"), layout.Extra("video1", ExtraKind.Interviews));
        Assert.Equal(In("extras", "deleted-scenes.mkv"), layout.Extra("deleted-scenes", ExtraKind.Other));
    }

    [Fact]
    public void Cuts_are_versions_whose_label_follows_the_dash()
    {
        // The guide's examples: "300 (2006) - extended edition.mp4", "300 (2006) - directors cut.mp4".
        var layout = new MovieLayout(Path.Combine("Movies", "300 (2006)"), Emby);

        Assert.Equal(Path.Combine("Movies", "300 (2006)", "300 (2006) - extended edition.mkv"), layout.MainFeature("extended edition"));
        Assert.Equal(Path.Combine("Movies", "300 (2006)", "300 (2006) - directors cut.mkv"), layout.MainFeature("directors cut"));
    }
}
