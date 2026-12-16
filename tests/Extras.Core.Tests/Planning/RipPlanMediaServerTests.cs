using Extras.Core.Matching;
using Extras.Core.Output.MediaServers;
using Extras.Core.Planning;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Planning;

/// <summary>The checklist's paths and "already saved" checks follow the chosen media server.</summary>
public class RipPlanMediaServerTests : IDisposable
{
    private readonly string _library = Directory.CreateTempSubdirectory("plan-server-").FullName;
    private readonly string _movie;

    public RipPlanMediaServerTests() => _movie = Path.Combine(_library, "The Northman (2022)");

    public void Dispose() => Directory.Delete(_library, recursive: true);

    private string InMovie(params string[] parts) => Path.Combine([_movie, .. parts]);

    private RipPlan NorthmanPlan(MediaServerProfile profile) => RipPlan.Create(
        TitleMatcher.Match(
            Build.Disc(
                Build.Title(0, "2:16:53"),
                Build.Title(1, "0:11:17"),
                Build.Title(2, "0:04:02"),
                Build.Title(3, "0:03:10")),
            Build.Release([
                Build.Extra("An Ageless Epic", "11:17"),
                Build.Extra("Hel's Gate Open", "4:02", section: "Deleted Scenes"),
            ])),
        _movie,
        profile);

    private static PlannedTitle Title(RipPlan plan, int index) => plan.Titles.Single(t => t.Title.Index == index);

    [Fact]
    public void Plans_without_a_server_are_laid_out_for_Jellyfin()
    {
        var plan = RipPlan.Create(NorthmanPlan(MediaServerProfile.Plex).MatchResult, _movie);

        Assert.Same(MediaServerProfile.Jellyfin, plan.Profile);
    }

    [Fact]
    public void Plex_extras_go_in_plexs_folders()
    {
        var plan = NorthmanPlan(MediaServerProfile.Plex);
        var paths = plan.Paths();

        Assert.Equal(InMovie("The Northman (2022).mkv"), paths[Title(plan, 0)]);
        Assert.Equal(InMovie("Featurettes", "An Ageless Epic.mkv"), paths[Title(plan, 1)]);
        Assert.Equal(InMovie("Deleted Scenes", "Hel's Gate Open.mkv"), paths[Title(plan, 2)]);
        Assert.Equal(InMovie("Other", "Title 3.mkv"), paths[Title(plan, 3)]);
    }

    [Fact]
    public void Emby_puts_unidentified_titles_in_its_plain_extras_folder()
    {
        var plan = NorthmanPlan(MediaServerProfile.Emby);

        Assert.Equal(InMovie("extras", "Title 3.mkv"), plan.Paths()[Title(plan, 3)]);
    }

    [Fact]
    public void Kodi_extras_all_go_in_Extras()
    {
        var plan = NorthmanPlan(MediaServerProfile.Kodi);
        var paths = plan.Paths();

        Assert.Equal(InMovie("Extras", "An Ageless Epic.mkv"), paths[Title(plan, 1)]);
        Assert.Equal(InMovie("Extras", "Hel's Gate Open.mkv"), paths[Title(plan, 2)]);
    }

    [Fact]
    public void Keeping_both_films_makes_a_version_for_every_server()
    {
        foreach (var profile in MediaServerProfile.All)
        {
            var plan = NorthmanPlan(profile);
            plan.KeepBothFilms();

            Assert.Equal(InMovie("The Northman (2022) - 1080p.mkv"), plan.Paths()[Title(plan, 0)]);
        }
    }

    [Fact]
    public void Already_saved_extras_are_looked_for_in_the_servers_folders()
    {
        Directory.CreateDirectory(InMovie("Extras"));
        File.WriteAllText(InMovie("Extras", "An Ageless Epic.mkv"), "ripped last time");

        var kodi = NorthmanPlan(MediaServerProfile.Kodi);
        Assert.Same(Title(kodi, 1), Assert.Single(kodi.UntickAlreadySaved()));

        // A Jellyfin plan looks in featurettes, so the Kodi copy doesn't count.
        var jellyfin = NorthmanPlan(MediaServerProfile.Jellyfin);
        Assert.Empty(jellyfin.UntickAlreadySaved());
    }
}
