using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Tests.Output.MediaServers;

/// <summary>
/// Kodi's rules, from its source (xbmc/xbmc, see docs/media-servers.md): from Kodi 21, every video
/// in a folder named "Extras" beside the film is one of its extras, named after the file. Kodi has
/// no kinds of extra, and a subfolder would show in the extra's name, so they all go straight in.
/// </summary>
public class KodiProfileTests
{
    private static readonly MediaServerProfile Kodi = MediaServerProfile.Kodi;

    private static readonly string Folder = Path.Combine("Movies", "The Northman (2022)");

    private static string In(params string[] parts) => Path.Combine([Folder, .. parts]);

    [Fact]
    public void Every_kind_of_extra_goes_in_the_one_extras_folder()
    {
        foreach (var kind in Enum.GetValues<ExtraKind>())
            Assert.Equal("Extras", Kodi.ExtrasFolder(kind));
        Assert.Empty(Kodi.Kinds);
    }

    [Fact]
    public void Extras_sit_straight_in_extras_with_no_subfolder()
    {
        var layout = new MovieLayout(Folder, Kodi);

        Assert.Equal(In("Extras", "An Ageless Epic.mkv"), layout.Extra("An Ageless Epic", ExtraKind.Featurettes));
        Assert.Equal(In("Extras", "Hel's Gate Open.mkv"), layout.Extra("Hel's Gate Open", ExtraKind.DeletedScenes));
    }

    [Fact]
    public void Same_named_extras_of_different_kinds_are_numbered_since_they_share_a_folder()
    {
        var layout = new MovieLayout(Folder, Kodi);

        Assert.Equal(In("Extras", "Trailer.mkv"), layout.Extra("Trailer", ExtraKind.Trailers));
        Assert.Equal(In("Extras", "Trailer (2).mkv"), layout.Extra("Trailer", ExtraKind.Other));
    }

    [Fact]
    public void The_film_and_its_cuts_sit_in_the_films_folder()
    {
        var layout = new MovieLayout(Folder, Kodi);

        Assert.Equal(In("The Northman (2022) - Theatrical Cut.mkv"), layout.MainFeature("Theatrical Cut"));
        Assert.Equal(In("The Northman (2022) - Extended Cut.mkv"), layout.MainFeature("Extended Cut"));
    }
}
