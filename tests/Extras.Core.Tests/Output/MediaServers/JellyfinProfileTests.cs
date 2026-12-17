using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Tests.Output.MediaServers;

/// <summary>
/// Jellyfin's rules, from its source: Emby.Naming/Common/NamingOptions.cs (VideoExtraRules) and
/// Emby.Naming/Video/VideoListResolver.cs. MovieLayoutTests and RipPlanTests cover the rest of
/// Jellyfin's layout, since it's the default.
/// </summary>
public class JellyfinProfileTests
{
    private static readonly MediaServerProfile Jellyfin = MediaServerProfile.Jellyfin;

    [Fact]
    public void Folder_names_match_jellyfins_naming_rules()
    {
        // From Jellyfin's Emby.Naming/Common/NamingOptions.cs (VideoExtraRules, DirectoryName).
        Assert.Equal(
            ["behind the scenes", "deleted scenes", "featurettes", "interviews", "scenes", "shorts", "trailers", "clips", "other"],
            Jellyfin.Kinds.Select(Jellyfin.ExtrasFolder));
    }

    [Fact]
    public void Every_kind_has_its_own_folder()
    {
        Assert.Equal(Enum.GetValues<ExtraKind>(), Jellyfin.Kinds);
    }

    [Fact]
    public void Is_the_default_layout()
    {
        Assert.Same(Jellyfin, new MovieLayout("The Northman (2022)").Profile);
    }
}
