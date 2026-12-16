using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Tests.Output.MediaServers;

/// <summary>Rules every profile must keep, whatever its server.</summary>
public class MediaServerProfileTests
{
    public static TheoryData<MediaServer> Servers() => new(Enum.GetValues<MediaServer>());

    [Fact]
    public void Jellyfin_comes_first_and_every_server_has_a_profile()
    {
        Assert.Equal([MediaServer.Jellyfin, MediaServer.Emby, MediaServer.Plex, MediaServer.Kodi], MediaServerProfile.All.Select(p => p.Server));
        foreach (var server in Enum.GetValues<MediaServer>())
            Assert.Equal(server, MediaServerProfile.For(server).Server);
    }

    [Theory]
    [MemberData(nameof(Servers))]
    public void Every_kind_of_extra_has_a_folder_the_server_knows(MediaServer server)
    {
        var profile = MediaServerProfile.For(server);
        var known = profile.Kinds.Select(profile.ExtrasFolder).ToHashSet();

        foreach (var kind in Enum.GetValues<ExtraKind>())
        {
            var folder = profile.ExtrasFolder(kind);
            Assert.False(string.IsNullOrWhiteSpace(folder));
            Assert.True(known.Count == 0 || known.Contains(folder), $"{server}: {kind} goes in {folder}, which isn't one of its folders");
        }
    }

    [Theory]
    [MemberData(nameof(Servers))]
    public void Each_kind_the_server_lists_has_a_folder_of_its_own(MediaServer server)
    {
        var profile = MediaServerProfile.For(server);

        Assert.Equal(profile.Kinds.Count, profile.Kinds.Select(profile.ExtrasFolder).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [MemberData(nameof(Servers))]
    public void The_film_is_named_after_its_folder_and_cuts_are_versions_beside_it(MediaServer server)
    {
        var profile = MediaServerProfile.For(server);

        Assert.Equal("The Northman (2022)", profile.FilmName("The Northman (2022)"));
        Assert.Equal("The Northman (2022) - Extended Cut", profile.VersionName("The Northman (2022)", "Extended Cut"));
    }

    [Theory]
    [MemberData(nameof(Servers))]
    public void Messages_name_the_server(MediaServer server)
    {
        var profile = MediaServerProfile.For(server);

        Assert.Equal(server.ToString(), profile.Name);
        Assert.Contains(profile.Name, profile.CutsNote);
        Assert.Contains(profile.Name, profile.KeepBothNote);
    }
}
