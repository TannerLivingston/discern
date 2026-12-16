using Extras.Core.DvdCompare;
using Extras.Core.MakeMkv;
using Extras.Core.Matching;
using Extras.Core.Output;
using Extras.Core.Output.MediaServers;
using Extras.Core.Planning;
using Extras.Core.Ripping;
using Extras.Core.Tests.MakeMkv;
using Extras.Core.Tests.Matching;

namespace Extras.Core.Tests.Planning;

/// <summary>A TV disc's plan: episodes in season folders, extras beside them, and what's already saved. Made-up show and paths.</summary>
public class EpisodePlanTests : IDisposable
{
    private readonly string _library = Directory.CreateTempSubdirectory("tv-plan-").FullName;
    private readonly string _show;

    public EpisodePlanTests() => _show = Path.Combine(_library, "Quillfeather Bay (2011)");

    public void Dispose() => Directory.Delete(_library, recursive: true);

    private string InShow(params string[] parts) => Path.Combine([_show, .. parts]);

    private static readonly TvShow Show = new(
        new FilmTitle("Quillfeather Bay", 2011, null),
        Enumerable.Range(1, 10).Select(n => new GuideEpisode(2, n, $"Name {n}", null)).ToList(),
        "TVmaze");

    private static DiscInfo Disc() => Build.Disc(
        Build.Title(0, "1:27:59"),
        Build.Title(1, "0:44:00"),
        Build.Title(2, "0:43:58"),
        Build.Title(3, "0:12:40"),
        Build.Title(4, "0:00:20"));

    private RipPlan Plan(MediaServerProfile? profile = null, int firstEpisode = 1)
    {
        var match = EpisodeMatcher.Assign(Disc(), new EpisodeNumber(2, firstEpisode), Show.Guide);
        return RipPlan.CreateForShow(match, Show, _show, profile);
    }

    private static PlannedTitle Title(RipPlan plan, int index) => plan.Titles.Single(t => t.Title.Index == index);

    private void Save(params string[] parts)
    {
        var path = InShow(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }

    [Fact]
    public void Episodes_are_ticked_and_saved_in_their_season_folder()
    {
        var plan = Plan();
        var paths = plan.Paths();

        Assert.True(plan.IsTv);
        Assert.Equal([1, 2], plan.Ticked.Select(t => t.Title.Index));
        Assert.Equal(InShow("Season 02", "Quillfeather Bay (2011) S02E01 Name 1.mkv"), paths[Title(plan, 1)]);
        Assert.Equal(InShow("Season 02", "Quillfeather Bay (2011) S02E02 Name 2.mkv"), paths[Title(plan, 2)]);
        Assert.Equal(TitleRole.PlayAll, Title(plan, 0).Match.Role);
        Assert.False(Title(plan, 0).Ticked);
    }

    [Fact]
    public void A_one_season_discs_extras_go_in_that_season_where_the_server_allows()
    {
        var jellyfin = Plan();
        var extra = Title(jellyfin, 3);
        jellyfin.MakeExtra(extra, ExtraKind.Featurettes);
        extra.Name = "Making the Season";
        extra.Ticked = true;
        Assert.Equal(2, jellyfin.ExtrasSeason);
        Assert.Equal(InShow("Season 02", "featurettes", "Making the Season.mkv"), jellyfin.Paths()[extra]);

        var plex = Plan(MediaServerProfile.Plex);
        var plexExtra = Title(plex, 3);
        plex.MakeExtra(plexExtra, ExtraKind.Featurettes);
        plexExtra.Name = "Making the Season";
        Assert.Equal(InShow("Featurettes", "Making the Season.mkv"), plex.Paths()[plexExtra]);
    }

    [Fact]
    public void A_disc_of_several_seasons_keeps_its_extras_with_the_show()
    {
        var plan = Plan();
        plan.MakeEpisode(Title(plan, 2), new EpisodeNumber(3, 1));
        var extra = Title(plan, 3);
        plan.MakeExtra(extra, ExtraKind.Interviews);
        extra.Name = "The Cast";

        Assert.Null(plan.ExtrasSeason);
        Assert.Equal(InShow("interviews", "The Cast.mkv"), plan.Paths()[extra]);
        Assert.Equal(InShow("Season 03", "Quillfeather Bay (2011) S03E01.mkv"), plan.Paths()[Title(plan, 2)]);
    }

    [Fact]
    public void Episodes_already_saved_under_any_name_start_unticked()
    {
        // An earlier rip, named by another tool in Plex's style.
        Save("Season 02", "Quillfeather Bay - s02e02 - The Keepers Log.mp4");
        var plan = Plan();

        var saved = plan.UntickAlreadySaved();

        var episode = Assert.Single(saved);
        Assert.Equal(2, episode.Title.Index);
        Assert.True(episode.AlreadySaved);
        Assert.False(episode.Ticked);
        Assert.True(Title(plan, 1).Ticked);
    }

    [Fact]
    public void The_first_unsaved_episode_is_where_numbering_starts()
    {
        Save("Season 02", "Quillfeather Bay (2011) S02E01 Name 1.mkv");
        Save("Season 02", "Quillfeather Bay (2011) S02E02-E03 Name 2 & Name 3.mkv");
        Save("Season 02", "Quillfeather Bay (2011) S02E04 Name 4.mkv");
        Save("Season 02", "notes.txt");

        var layout = new EpisodeLayout(_show);

        Assert.Equal(5, layout.FirstUnsaved(2));
        Assert.Equal(4, layout.SavedCount(2));
        Assert.Equal(1, layout.FirstUnsaved(3));
    }

    [Fact]
    public void Numbering_from_another_episode_renames_from_the_guide_and_rechecks_whats_saved()
    {
        Save("Season 02", "Quillfeather Bay (2011) S02E06 Name 6.mkv");
        var plan = Plan();
        Title(plan, 2).Name = "Typed By Hand";
        Title(plan, 2).Renamed = true;

        var saved = plan.NumberEpisodesFrom(new EpisodeNumber(2, 5));

        Assert.Equal(new EpisodeNumber(2, 5), Title(plan, 1).Episode);
        Assert.Equal("Name 5", Title(plan, 1).Name);
        Assert.Equal(new EpisodeNumber(2, 6), Title(plan, 2).Episode);
        Assert.Equal("Typed By Hand", Title(plan, 2).Name);
        Assert.Equal(Title(plan, 2), Assert.Single(saved));
        Assert.False(Title(plan, 2).Ticked);

        // Back to the start: episode 2 isn't saved, so it's ticked again.
        Assert.Empty(plan.NumberEpisodesFrom(new EpisodeNumber(2, 1)));
        Assert.True(Title(plan, 2).Ticked);
        Assert.False(Title(plan, 2).AlreadySaved);
    }

    [Fact]
    public void A_title_can_be_made_an_episode_holding_two_named_from_the_guide()
    {
        var plan = Plan();
        var title = Title(plan, 0);

        plan.MakeEpisode(title, new EpisodeNumber(2, 7, 8));

        Assert.True(title.Ticked);
        Assert.Equal("Name 7 & Name 8", title.Name);
        Assert.Equal(InShow("Season 02", "Quillfeather Bay (2011) S02E07-E08 Name 7 & Name 8.mkv"), plan.Paths()[title]);
    }

    [Fact]
    public void An_episode_can_be_made_an_extra()
    {
        var plan = Plan();
        var title = Title(plan, 2);

        plan.MakeExtra(title, ExtraKind.DeletedScenes);

        Assert.Equal(PlannedRole.Extra, title.Role);
        Assert.Equal(InShow("Season 02", "deleted scenes", "Name 2.mkv"), plan.Paths()[title]);
        Assert.Single(plan.Episodes);
    }

    [Fact]
    public void A_TheDiscDB_plan_keeps_its_names_until_an_episode_is_renumbered()
    {
        var entry = new Extras.Core.TheDiscDb.KnownDisc(new FilmTitle("Quillfeather Bay", 2011, null), "Series", "Season 1", 1, "", "Blu-ray", "0", [
            new(0, "00001.mpls", "", Build.Length("0:44:00"), 0, "Episode", "Low Tide", "1", "1"),
            new(1, "00002.mpls", "", Build.Length("0:43:58"), 0, "Episode", "The Keeper's Log", "1", "2"),
        ]);
        var match = EpisodeMatcher.Match(Disc(), entry)!;
        var plan = RipPlan.CreateForShow(match, new TvShow(entry.Film, []), _show);

        Assert.Equal(InShow("Season 01", "Quillfeather Bay (2011) S01E02 The Keeper's Log.mkv"), plan.Paths()[Title(plan, 2)]);

        plan.MakeEpisode(Title(plan, 2), new EpisodeNumber(1, 9));
        Assert.Equal("", Title(plan, 2).Name);
        plan.MakeEpisode(Title(plan, 2), new EpisodeNumber(1, 2));
        Assert.Equal("The Keeper's Log", Title(plan, 2).Name);
    }

    [Fact]
    public async Task A_ripped_episode_is_saved_in_its_season_folder_through_the_library_writer()
    {
        var makeMkv = new FakeMakeMkv { Reply = _ => FakeMakeMkv.RipSucceeded };
        makeMkv.OnRip = (title, folder) => File.WriteAllText(Path.Combine(folder, $"QUILLFEATHER_t{title:00}.mkv"), "episode");
        var plan = Plan();
        var episode = Title(plan, 1);

        using var writer = LibraryWriter.Start(plan.MovieFolder);
        var outcome = await new RipSession(new MakeMkvClient(makeMkv), 0, _ => episode.Title.Duration)
            .RipAsync(writer, episode, plan.Paths()[episode], false, null, CancellationToken.None);

        Assert.Equal(RipOutcomeKind.Saved, outcome.Kind);
        Assert.Equal(InShow("Season 02", "Quillfeather Bay (2011) S02E01 Name 1.mkv"), outcome.Path);
        Assert.True(File.Exists(outcome.Path));
    }
}
