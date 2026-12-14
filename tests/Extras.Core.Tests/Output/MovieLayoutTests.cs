using Extras.Core.Output;

namespace Extras.Core.Tests.Output;

public class MovieLayoutTests
{
    private static readonly string Folder = Path.Combine("Movies", "The Northman (2022)");

    private static string In(params string[] parts) => Path.Combine([Folder, .. parts]);

    [Fact]
    public void The_film_is_named_after_its_folder()
    {
        var layout = new MovieLayout(Folder);

        Assert.Equal("The Northman (2022)", layout.FolderName);
        Assert.Equal(In("The Northman (2022).mkv"), layout.MainFeature());
    }

    [Fact]
    public void Several_cuts_are_named_as_jellyfin_versions()
    {
        var layout = new MovieLayout(Folder);

        Assert.Equal(In("The Northman (2022) - Theatrical Cut.mkv"), layout.MainFeature("Theatrical Cut"));
        Assert.Equal(In("The Northman (2022) - Extended Cut.mkv"), layout.MainFeature("Extended Cut"));
    }

    [Fact]
    public void A_second_unlabelled_copy_of_the_film_stays_a_version_not_a_new_movie()
    {
        var layout = new MovieLayout(Folder);

        Assert.Equal(In("The Northman (2022).mkv"), layout.MainFeature());
        Assert.Equal(In("The Northman (2022) - Version 2.mkv"), layout.MainFeature());
        Assert.Equal(In("The Northman (2022) - Version 3.mkv"), layout.MainFeature());
    }

    [Fact]
    public void Version_labels_are_made_safe_for_file_names()
    {
        var layout = new MovieLayout(Folder);

        Assert.Equal(In("The Northman (2022) - Director - Cut.mkv"), layout.MainFeature("Director: Cut"));
    }

    [Fact]
    public void Extras_go_in_the_folder_for_their_kind()
    {
        var layout = new MovieLayout(Folder);

        Assert.Equal(In("featurettes", "An Ageless Epic.mkv"), layout.Extra("An Ageless Epic", ExtraKind.Featurettes));
        Assert.Equal(In("deleted scenes", "Hel's Gate Open.mkv"), layout.Extra("Hel's Gate Open", ExtraKind.DeletedScenes));
        Assert.Equal(In("behind the scenes", "Making Of.mkv"), layout.Extra("Making Of", ExtraKind.BehindTheScenes));
    }

    [Fact]
    public void Same_named_extras_get_numbered_only_within_one_folder()
    {
        var layout = new MovieLayout(Folder);

        Assert.Equal(In("trailers", "Trailer.mkv"), layout.Extra("Trailer", ExtraKind.Trailers));
        Assert.Equal(In("trailers", "Trailer (2).mkv"), layout.Extra("Trailer", ExtraKind.Trailers));
        Assert.Equal(In("other", "Trailer.mkv"), layout.Extra("Trailer", ExtraKind.Other));
    }

    [Fact]
    public void A_trailing_separator_on_the_folder_is_ignored()
    {
        var layout = new MovieLayout(Folder + Path.DirectorySeparatorChar);

        Assert.Equal(In("The Northman (2022).mkv"), layout.MainFeature());
    }
}
