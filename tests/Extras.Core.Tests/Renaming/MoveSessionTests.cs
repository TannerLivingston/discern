using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Renaming;
using Extras.Core.Ripping;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Renaming;

/// <summary>From a folder of MKVs to the film's folder: read, matched, planned, moved.</summary>
public class MoveSessionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("rename-").FullName;
    private readonly string _ripped;
    private readonly string _movie;

    public MoveSessionTests()
    {
        _ripped = Path.Combine(_root, "Ripped", "APOLLO_13");
        _movie = Path.Combine(_root, "Movies", "Apollo 13 (1995)");
        MiniMkv.Write(Path.Combine(_ripped, "title_t00.mkv"), Build.Length("2:20:14"), sizeBytes: 9_000);
        MiniMkv.Write(Path.Combine(_ripped, "title_t01.mkv"), Build.Length("0:11:40"), sizeBytes: 3_000);
        MiniMkv.Write(Path.Combine(_ripped, "title_t02.mkv"), Build.Length("0:02:30"), sizeBytes: 2_000);
        File.WriteAllText(Path.Combine(_ripped, "title_t03.mkv"), "cut short");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string InMovie(params string[] parts) => Path.Combine([_movie, .. parts]);

    private (RippedFolder Files, RipPlan Plan) Plan()
    {
        var files = RippedFolder.Read(_ripped);
        var release = Build.Release([Build.Extra("Apollo 13 - 20 Years Later", "11:40"), Build.Extra("Theatrical Trailer", "2:30")]);
        var plan = RipPlan.Create(TitleMatcher.Match(files.Disc, release), _movie);
        plan.FromFiles = true;
        return (files, plan);
    }

    private static List<RipOutcome> MoveTicked(RippedFolder files, RipPlan plan, bool copy)
    {
        var paths = plan.Paths();
        var session = new MoveSession(files, copy);
        using var writer = LibraryWriter.Start(plan.MovieFolder);
        return plan.Ticked.Select(t => session.Move(writer, t, paths[t], plan.ReplaceExistingFilm && t.Role == PlannedRole.Film)).ToList();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Moves_the_ticked_files_under_their_names_and_leaves_the_rest_alone(bool copy)
    {
        var (files, plan) = Plan();
        var trailer = plan.Titles.Single(t => t.Title.OutputFileName == "title_t02.mkv");
        trailer.Ticked = false;

        var outcomes = MoveTicked(files, plan, copy);

        Assert.All(outcomes, o => Assert.Equal(RipOutcomeKind.Saved, o.Kind));
        Assert.True(File.Exists(InMovie("Apollo 13 (1995).mkv")));
        Assert.True(File.Exists(InMovie("featurettes", "Apollo 13 - 20 Years Later.mkv")));
        Assert.False(Directory.Exists(InMovie("trailers")));
        Assert.Equal(["title_t02.mkv", "title_t03.mkv"], Directory.GetFiles(_ripped).Select(Path.GetFileName).Order());
        Assert.False(Directory.Exists(InMovie(LibraryWriter.StagingFolderName)));
        Assert.True(Directory.Exists(_ripped));
    }

    [Fact]
    public void Files_already_in_the_library_are_unticked_and_a_film_that_appears_meanwhile_is_kept_beside_it()
    {
        var (files, plan) = Plan();
        Directory.CreateDirectory(InMovie("featurettes"));
        File.WriteAllText(InMovie("featurettes", "Apollo 13 - 20 Years Later.mkv"), "saved before");

        var unticked = plan.UntickAlreadySaved();
        Assert.Equal(["Apollo 13 - 20 Years Later"], unticked.Select(t => t.Name));

        // The film appears after the checklist was made.
        File.WriteAllText(InMovie("Apollo 13 (1995).mkv"), "the 4K copy");
        var outcomes = MoveTicked(files, plan, copy: false);

        var film = Assert.Single(outcomes, o => o.Title.Role == PlannedRole.Film);
        Assert.Equal(InMovie("Apollo 13 (1995) - 1080p.mkv"), film.Path);
        Assert.Equal("the 4K copy", File.ReadAllText(InMovie("Apollo 13 (1995).mkv")));
        Assert.Equal("saved before", File.ReadAllText(InMovie("featurettes", "Apollo 13 - 20 Years Later.mkv")));
        Assert.True(File.Exists(Path.Combine(_ripped, "title_t01.mkv")));
    }

    [Fact]
    public void Replaces_the_film_when_the_user_chose_to()
    {
        var (files, plan) = Plan();
        Directory.CreateDirectory(_movie);
        File.WriteAllText(InMovie("Apollo 13 (1995).mkv"), "the old film");
        plan.ReplaceExistingFilm = true;

        var outcomes = MoveTicked(files, plan, copy: true);

        var film = Assert.Single(outcomes, o => o.Title.Role == PlannedRole.Film);
        Assert.Equal(InMovie("Apollo 13 (1995).mkv"), film.Path);
        Assert.NotEqual("the old film", File.ReadAllText(film.Path!));
        Assert.False(File.Exists(Path.Combine(_ripped, "title_t00.mkv")));
    }

    [Fact]
    public void Two_folders_on_the_computers_own_drive_are_on_the_same_volume()
    {
        Assert.True(Volumes.Same(_ripped, _movie));
        Assert.Equal("/Volumes/media", Volumes.MountPointOf("/Volumes/media/Movies/Film", ["/", "/Volumes/media", "/Volumes/med"]));
        Assert.Equal("/", Volumes.MountPointOf("/Users/someone/Movies", ["/", "/Volumes/media"]));
    }
}
