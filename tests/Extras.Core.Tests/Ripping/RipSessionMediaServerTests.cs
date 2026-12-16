using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Output.MediaServers;
using Extras.Core.Planning;
using Extras.Core.Ripping;
using Extras.Core.Tests.MakeMkv;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Ripping;

/// <summary>Files the rip itself names (one to check, a film that appeared meanwhile) follow the chosen media server.</summary>
public class RipSessionMediaServerTests : IDisposable
{
    private readonly string _library = Directory.CreateTempSubdirectory("rip-server-").FullName;
    private readonly string _movie;
    private readonly FakeMakeMkv _makeMkv = new();
    private TimeSpan? _ripLength;

    public RipSessionMediaServerTests()
    {
        _movie = Path.Combine(_library, "Apollo 13 (1995)");
        _makeMkv.Reply = _ => FakeMakeMkv.RipSucceeded;
        _makeMkv.OnRip = (title, folder) => File.WriteAllText(Path.Combine(folder, $"APOLLO_13_t{title:00}.mkv"), $"title {title}");
    }

    public void Dispose() => Directory.Delete(_library, recursive: true);

    private string InMovie(params string[] parts) => Path.Combine([_movie, .. parts]);

    private RipPlan Plan(MediaServerProfile profile) => RipPlan.Create(
        TitleMatcher.Match(
            Build.Disc(Build.Title(0, "2:20:14"), Build.Title(3, "0:11:40")),
            Build.Release([Build.Extra("Apollo 13 - 20 Years Later", "11:40")])),
        _movie,
        profile);

    private RipSession Session(MediaServerProfile profile) => new(new MakeMkvClient(_makeMkv), 0, _ => _ripLength) { Profile = profile };

    private static PlannedTitle Title(RipPlan plan, int index) => plan.Titles.Single(t => t.Title.Index == index);

    [Theory]
    [InlineData(MediaServer.Jellyfin, "other")]
    [InlineData(MediaServer.Emby, "extras")]
    [InlineData(MediaServer.Plex, "Other")]
    [InlineData(MediaServer.Kodi, "Extras")]
    public async Task A_rip_to_check_goes_where_the_server_keeps_other_extras(MediaServer server, string folder)
    {
        var profile = MediaServerProfile.For(server);
        var plan = Plan(profile);
        var extra = Title(plan, 3);
        _ripLength = TimeSpan.FromMinutes(5);

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session(profile).RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.SavedForChecking, outcome.Kind);
        Assert.Equal(InMovie(folder, "Unidentified title 3 (5-00).mkv"), outcome.Path);
    }

    [Fact]
    public async Task Plex_extras_are_saved_in_plexs_folders()
    {
        var plan = Plan(MediaServerProfile.Plex);
        var extra = Title(plan, 3);
        _ripLength = extra.Title.Duration;

        using var writer = LibraryWriter.Start(_movie);
        var outcome = await Session(MediaServerProfile.Plex).RipAsync(writer, extra, plan.Paths()[extra], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Saved, outcome.Kind);
        Assert.Equal(InMovie("Featurettes", "Apollo 13 - 20 Years Later.mkv"), outcome.Path);
    }
}
