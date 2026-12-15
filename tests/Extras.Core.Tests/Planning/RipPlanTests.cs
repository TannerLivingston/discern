using Extras.Core.DvdCompare;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Planning;

public class RipPlanTests : IDisposable
{
    private readonly string _library = Directory.CreateTempSubdirectory("plan-").FullName;
    private readonly string _movie;

    public RipPlanTests() => _movie = Path.Combine(_library, "The Northman (2022)");

    public void Dispose() => Directory.Delete(_library, recursive: true);

    private string InMovie(params string[] parts) => Path.Combine([_movie, .. parts]);

    private RipPlan NorthmanPlan() => RipPlan.Create(
        TitleMatcher.Match(
            Build.Disc(
                Build.Title(0, "2:16:53"),
                Build.Title(1, "0:11:17"),
                Build.Title(2, "0:00:33"),
                Build.Title(3, "0:03:10")),
            Build.Release([
                Build.Extra("An Ageless Epic", "11:17"),
                Build.Extra("House of Gucci", "0:33", section: "Start-up Trailers"),
            ])),
        _movie);

    private static PlannedTitle Title(RipPlan plan, int index) => plan.Titles.Single(t => t.Title.Index == index);

    [Fact]
    public void The_film_and_listed_extras_are_ticked_and_laid_out_for_Jellyfin()
    {
        var plan = NorthmanPlan();
        var paths = plan.Paths();

        Assert.True(Title(plan, 0).Ticked);
        Assert.Equal(InMovie("The Northman (2022).mkv"), paths[Title(plan, 0)]);
        Assert.True(Title(plan, 1).Ticked);
        Assert.Equal(InMovie("featurettes", "An Ageless Epic.mkv"), paths[Title(plan, 1)]);
    }

    [Fact]
    public void Start_up_trailers_and_unidentified_titles_are_left_unticked()
    {
        var plan = NorthmanPlan();
        var paths = plan.Paths();

        Assert.False(Title(plan, 2).Ticked);
        Assert.Equal(InMovie("other", "House of Gucci.mkv"), paths[Title(plan, 2)]);
        Assert.False(Title(plan, 3).Ticked);
        Assert.Equal(InMovie("other", "Title 3.mkv"), paths[Title(plan, 3)]);
        Assert.Equal(2, plan.Ticked.Count());
    }

    [Fact]
    public void Marking_another_title_as_the_film_unticks_the_old_one()
    {
        var plan = NorthmanPlan();

        plan.MakeFilm(Title(plan, 3));

        Assert.Equal(PlannedRole.Film, Title(plan, 3).Role);
        Assert.Equal(PlannedRole.Extra, Title(plan, 0).Role);
        Assert.False(Title(plan, 0).Ticked);
        Assert.Equal(InMovie("The Northman (2022).mkv"), plan.Paths()[Title(plan, 3)]);
    }

    [Fact]
    public void Keeping_both_films_names_this_one_by_resolution()
    {
        var plan = NorthmanPlan();

        plan.KeepBothFilms();

        Assert.Equal(InMovie("The Northman (2022) - 1080p.mkv"), plan.Paths()[Title(plan, 0)]);
    }

    [Fact]
    public void Two_cuts_on_one_disc_are_both_labelled()
    {
        var plan = RipPlan.Create(
            TitleMatcher.Match(
                Build.Disc(Build.Title(0, "1:52:36"), Build.Title(1, "2:08:09")),
                Build.Release([],
                    new FilmVersion("Theatrical Cut", Build.Length("1:52:35"), null),
                    new FilmVersion("Extended Cut", Build.Length("2:08:10"), null))),
            _movie);

        Assert.Equal(InMovie("The Northman (2022) - Theatrical Cut.mkv"), plan.Paths()[Title(plan, 0)]);
        Assert.Equal(InMovie("The Northman (2022) - Extended Cut.mkv"), plan.Paths()[Title(plan, 1)]);

        Title(plan, 1).Ticked = false;
        Assert.Equal(InMovie("The Northman (2022).mkv"), plan.Paths()[Title(plan, 0)]);
    }

    [Fact]
    public void An_unticked_title_never_takes_a_ticked_titles_name()
    {
        var plan = NorthmanPlan();
        Title(plan, 3).Name = "An Ageless Epic";
        plan.MakeExtra(Title(plan, 3), ExtraKind.Featurettes);

        var paths = plan.Paths();

        Assert.Equal(InMovie("featurettes", "An Ageless Epic.mkv"), paths[Title(plan, 1)]);
        Assert.Equal(InMovie("featurettes", "An Ageless Epic (2).mkv"), paths[Title(plan, 3)]);
    }

    [Fact]
    public void Extras_already_in_the_folder_are_unticked()
    {
        Directory.CreateDirectory(InMovie("featurettes"));
        File.WriteAllText(InMovie("featurettes", "An Ageless Epic.mkv"), "ripped last time");
        var plan = NorthmanPlan();

        var unticked = plan.UntickAlreadySaved();

        Assert.Same(Title(plan, 1), Assert.Single(unticked));
        Assert.False(Title(plan, 1).Ticked);
        Assert.True(Title(plan, 1).AlreadySaved);
        Assert.True(Title(plan, 0).Ticked);
    }

    [Fact]
    public void A_film_already_in_the_folder_is_unticked_too()
    {
        Directory.CreateDirectory(_movie);
        File.WriteAllText(InMovie("The Northman (2022).mkv"), "ripped last time");
        var plan = NorthmanPlan();

        var unticked = plan.UntickAlreadySaved();

        Assert.Same(plan.Film, Assert.Single(unticked));
        Assert.False(plan.Film!.Ticked);
        Assert.True(plan.Film.AlreadySaved);
        Assert.False(plan.FilmAlreadySaved); // nothing to ask unless it's ticked again
        Assert.True(Title(plan, 1).Ticked);
    }

    [Fact]
    public void A_film_already_in_the_folder_is_noticed()
    {
        var plan = NorthmanPlan();
        Assert.False(plan.FilmAlreadySaved);

        Directory.CreateDirectory(_movie);
        File.WriteAllText(InMovie("The Northman (2022).mkv"), "the 4K copy");

        Assert.True(plan.FilmAlreadySaved);
    }
}
