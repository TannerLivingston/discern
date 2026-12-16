using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Tests.Output.MediaServers;

/// <summary>
/// Plex's rules, from its "Local Files for Movie Trailers and Extras" and "Naming and organizing
/// your Movie files" articles (see docs/media-servers.md): the eight extras folders, and versions
/// named like "Pulp Fiction (1994) - 1080p.mkv" in the film's folder.
/// </summary>
public class PlexProfileTests
{
    private static readonly MediaServerProfile Plex = MediaServerProfile.Plex;

    private static readonly string Folder = Path.Combine("Movies", "Pulp Fiction (1994)");

    private static string In(params string[] parts) => Path.Combine([Folder, .. parts]);

    [Fact]
    public void Folder_names_are_plexs_eight_extras_folders()
    {
        Assert.Equal(
            ["Behind The Scenes", "Deleted Scenes", "Featurettes", "Interviews", "Scenes", "Shorts", "Trailers", "Other"],
            Plex.Kinds.Select(Plex.ExtrasFolder));
    }

    [Fact]
    public void Clips_go_in_scenes()
    {
        // Plex has no clips folder.
        Assert.Equal("Scenes", Plex.ExtrasFolder(ExtraKind.Clips));
        Assert.DoesNotContain(ExtraKind.Clips, Plex.Kinds);
    }

    [Fact]
    public void Extras_go_in_folders_not_suffixes()
    {
        var layout = new MovieLayout(Folder, Plex);

        Assert.Equal(In("Featurettes", "Here Are Some Facts.mkv"), layout.Extra("Here Are Some Facts", ExtraKind.Featurettes));
        Assert.Equal(In("Deleted Scenes", "Lance and Jody.mkv"), layout.Extra("Lance and Jody", ExtraKind.DeletedScenes));
        Assert.Equal(In("Trailers", "Theatrical Trailer.mkv"), layout.Extra("Theatrical Trailer", ExtraKind.Trailers));
    }

    [Fact]
    public void A_second_copy_is_a_version_named_like_plexs_example()
    {
        // Plex's example: "Pulp Fiction (1994) - 1080p.mkv" beside "Pulp Fiction (1994) - SD.m4v".
        var layout = new MovieLayout(Folder, Plex);

        Assert.Equal(In("Pulp Fiction (1994).mkv"), layout.MainFeature());
        Assert.Equal(In("Pulp Fiction (1994) - 1080p.mkv"), layout.MainFeature("1080p"));
    }

    [Fact]
    public void Cuts_are_versions_in_the_same_folder_not_editions()
    {
        // Editions ("{edition-…}") need Plex Pass and a folder each, or no edition shows its extras.
        var layout = new MovieLayout(Path.Combine("Movies", "Blade Runner (1982)"), Plex);

        var cut = layout.MainFeature("Director's Cut");

        Assert.Equal(Path.Combine("Movies", "Blade Runner (1982)", "Blade Runner (1982) - Director's Cut.mkv"), cut);
        Assert.DoesNotContain("{edition-", cut);
    }
}
