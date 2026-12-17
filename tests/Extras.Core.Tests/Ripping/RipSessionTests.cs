using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Planning;
using Extras.Core.Ripping;
using Extras.Core.Tests.MakeMkv;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Ripping;

public class RipSessionTests : IDisposable
{
    private readonly string _library = Directory.CreateTempSubdirectory("rip-").FullName;
    private readonly string _movie;
    private readonly FakeMakeMkv _makeMkv = new();
    private TimeSpan? _ripLength;

    public RipSessionTests()
    {
        _movie = Path.Combine(_library, "Apollo 13 (1995)");
        _makeMkv.Reply = _ => FakeMakeMkv.RipSucceeded;
        _makeMkv.OnRip = (title, folder) => File.WriteAllText(Path.Combine(folder, $"APOLLO_13_t{title:00}.mkv"), $"title {title}");
    }

    public void Dispose() => Directory.Delete(_library, recursive: true);

    private string InMovie(params string[] parts) => Path.Combine([_movie, .. parts]);

    private RipPlan Plan() => RipPlan.Create(
        TitleMatcher.Match(
            Build.Disc(Build.Title(0, "2:20:14"), Build.Title(3, "0:11:40")),
            Build.Release([Build.Extra("Apollo 13 - 20 Years Later", "11:40")])),
        _movie);

    private RipSession Session() => new(new MakeMkvClient(_makeMkv), 0, _ => _ripLength);

    private static PlannedTitle Title(RipPlan plan, int index) => plan.Titles.Single(t => t.Title.Index == index);

    [Fact]
    public async Task Saves_an_extra_under_its_planned_name_and_cleans_up_staging()
    {
        var plan = Plan();
        var extra = Title(plan, 3);
        _ripLength = extra.Title.Duration;

        RipOutcome outcome;
        using (var writer = LibraryWriter.Start(_movie))
            outcome = await Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Saved, outcome.Kind);
        Assert.Equal(InMovie("featurettes", "Apollo 13 - 20 Years Later.mkv"), outcome.Path);
        Assert.Equal("title 3", File.ReadAllText(outcome.Path!));
        Assert.False(Directory.Exists(InMovie(LibraryWriter.StagingFolderName)));
    }

    [Fact]
    public async Task A_rip_whose_length_doesnt_match_is_saved_aside_for_checking()
    {
        var plan = Plan();
        var extra = Title(plan, 3);
        _ripLength = TimeSpan.FromMinutes(5);

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.SavedForChecking, outcome.Kind);
        Assert.Equal(InMovie("other", "Unidentified title 3 (5-00).mkv"), outcome.Path);
        Assert.False(File.Exists(InMovie("featurettes", "Apollo 13 - 20 Years Later.mkv")));
        Assert.Contains("wasn't named", outcome.Message);
    }

    [Fact]
    public async Task A_rip_whose_length_cant_be_read_is_still_saved()
    {
        var plan = Plan();
        var extra = Title(plan, 3);
        _ripLength = null;

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Saved, outcome.Kind);
    }

    [Fact]
    public async Task A_failed_rip_saves_nothing_and_its_partial_file_is_removed()
    {
        var plan = Plan();
        var extra = Title(plan, 3);
        _makeMkv.Reply = _ => FakeMakeMkv.RipFailed;

        RipOutcome outcome;
        using (var writer = LibraryWriter.Start(_movie))
            outcome = await Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Failed, outcome.Kind);
        Assert.Contains("MEDIUM ERROR", outcome.Message);
        Assert.Empty(Directory.EnumerateFiles(_movie, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_failed_rips_partial_file_is_deleted_straight_away_and_a_retry_saves_the_new_rip()
    {
        // As when the NAS drops part way through: MakeMKV leaves a partial file and reports a failure.
        var plan = Plan();
        var extra = Title(plan, 3);
        _ripLength = extra.Title.Duration;
        var folders = new List<string>();
        _makeMkv.OnRip = (title, folder) =>
        {
            folders.Add(folder);
            File.WriteAllText(Path.Combine(folder, $"APOLLO_13_t{title:00}.mkv"), $"try {folders.Count}");
        };
        _makeMkv.Reply = _ => FakeMakeMkv.RipFailed;

        using var writer = LibraryWriter.Start(_movie);
        var session = Session();
        var first = await session.RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Failed, first.Kind);
        Assert.Empty(Directory.EnumerateFiles(_movie, "*", SearchOption.AllDirectories));

        _makeMkv.Reply = _ => FakeMakeMkv.RipSucceeded;
        var retry = await session.RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Saved, retry.Kind);
        Assert.Equal(InMovie("featurettes", "Apollo 13 - 20 Years Later.mkv"), retry.Path);
        Assert.Equal("try 2", File.ReadAllText(retry.Path!));
        Assert.Equal(2, folders.Distinct().Count());
    }

    [Fact]
    public async Task A_library_folder_that_vanishes_during_a_rip_fails_that_title_without_crashing()
    {
        // The NAS share drops just as MakeMKV finishes, so its file can't be read back.
        var plan = Plan();
        var extra = Title(plan, 3);
        _makeMkv.OnRip = (_, folder) => Directory.Delete(folder);

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Failed, outcome.Kind);
        Assert.Contains("check it's still connected", outcome.Message);
    }

    [Fact]
    public async Task A_title_folder_that_cant_be_made_fails_that_title_without_crashing()
    {
        var plan = Plan();
        var extra = Title(plan, 3);

        using var writer = LibraryWriter.Start(_movie);
        // Something that isn't a folder where the staging folder was, as a stand-in for a share that's gone.
        Directory.Delete(writer.RunFolder);
        File.WriteAllText(writer.RunFolder, "");
        var outcome = await Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);
        File.Delete(writer.RunFolder);

        Assert.Equal(RipOutcomeKind.Failed, outcome.Kind);
        Assert.Empty(_makeMkv.Calls);
    }

    [Fact]
    public async Task No_file_from_MakeMKV_is_a_failure()
    {
        var plan = Plan();
        var extra = Title(plan, 3);
        _makeMkv.OnRip = null;
        _makeMkv.Reply = _ => [];

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Failed, outcome.Kind);
        Assert.Contains("stopped without saving", outcome.Message);
    }

    [Fact]
    public async Task A_film_that_appeared_meanwhile_is_kept_and_this_one_saved_as_a_version()
    {
        var plan = Plan();
        var film = Title(plan, 0);
        _ripLength = film.Title.Duration;
        Directory.CreateDirectory(_movie);
        File.WriteAllText(InMovie("Apollo 13 (1995).mkv"), "THE 4K COPY");

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session().RipAsync(writer, film, plan.Paths()[film], false, null, CancellationToken.None);

        Assert.Equal(InMovie("Apollo 13 (1995) - 1080p.mkv"), outcome.Path);
        Assert.Equal("THE 4K COPY", File.ReadAllText(InMovie("Apollo 13 (1995).mkv")));
    }

    [Fact]
    public async Task Replacing_the_film_happens_only_when_asked()
    {
        var plan = Plan();
        var film = Title(plan, 0);
        _ripLength = film.Title.Duration;
        Directory.CreateDirectory(_movie);
        File.WriteAllText(InMovie("Apollo 13 (1995).mkv"), "OLD");

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session().RipAsync(writer, film, plan.Paths()[film], replaceFilm: true, null, CancellationToken.None);

        Assert.Equal(InMovie("Apollo 13 (1995).mkv"), outcome.Path);
        Assert.Equal("title 0", File.ReadAllText(outcome.Path!));
    }

    [Fact]
    public async Task Stopping_throws_and_leaves_nothing_in_the_library()
    {
        var plan = Plan();
        var extra = Title(plan, 3);
        using var stop = new CancellationTokenSource();
        _makeMkv.OnRip = (title, folder) =>
        {
            File.WriteAllText(Path.Combine(folder, "partial.mkv"), "half");
            stop.Cancel();
        };

        using (var writer = LibraryWriter.Start(_movie))
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                Session().RipAsync(writer, extra, plan.Paths()[extra], false, null, stop.Token));

        Assert.Empty(Directory.EnumerateFiles(_movie, "*", SearchOption.AllDirectories));
    }
}
