using System.Text.RegularExpressions;
using Extras.Core.Output;
using Extras.Core.Output.MediaServers;

namespace Extras.Core.Tests.Output.MediaServers;

/// <summary>
/// Each server's TV rules (docs/media-servers.md, "TV shows"), tested with the examples from
/// that server's own documentation, and for Jellyfin and Kodi, against the patterns their
/// scanners use to read episode numbers.
/// </summary>
public class TvLayoutTests
{
    private static string Show(string name) => Path.Combine("TV Shows", name);

    private static string In(string show, params string[] parts) => Path.Combine([Show(show), .. parts]);

    // ---- Jellyfin ----

    [Fact]
    public void Jellyfin_episodes_follow_its_guide()
    {
        // jellyfin.org/docs/general/server/media/shows: "Awesome TV Show (2024) S01E01 episode name.mp4"
        // in "Season 01", and "Series Name A S01E01-E02.mkv" for two episodes in one file.
        var layout = new EpisodeLayout(Show("Awesome TV Show (2024)"), MediaServerProfile.Jellyfin);

        Assert.Equal(In("Awesome TV Show (2024)", "Season 01", "Awesome TV Show (2024) S01E01 episode name.mkv"),
            layout.Episode(new EpisodeNumber(1, 1), "episode name"));
        Assert.Equal(In("Awesome TV Show (2024)", "Season 01", "Awesome TV Show (2024) S01E01-E02.mkv"),
            layout.Episode(new EpisodeNumber(1, 1, 2), null));
        Assert.Equal(In("Awesome TV Show (2024)", "Season 05", "Awesome TV Show (2024) S05E10.mkv"),
            layout.Episode(new EpisodeNumber(5, 10), ""));
    }

    [Fact]
    public void Jellyfin_specials_go_in_season_00()
    {
        // "Show specials can be added in the Season 00 folder."
        var layout = new EpisodeLayout(Show("Awesome TV Show (2024)"), MediaServerProfile.Jellyfin);

        Assert.Equal(In("Awesome TV Show (2024)", "Season 00", "Awesome TV Show (2024) S00E01 Holiday Special.mkv"),
            layout.Episode(new EpisodeNumber(0, 1), "Holiday Special"));
    }

    [Fact]
    public void Jellyfin_extras_go_in_the_season_when_the_disc_is_one_season_otherwise_with_the_show()
    {
        // Its guide lists extras folders for both "series and season level folders".
        var oneSeason = new EpisodeLayout(Show("Awesome TV Show (2024)"), MediaServerProfile.Jellyfin, extrasSeason: 1);
        var severalSeasons = new EpisodeLayout(Show("Awesome TV Show (2024)"), MediaServerProfile.Jellyfin, extrasSeason: null);

        Assert.Equal(In("Awesome TV Show (2024)", "Season 01", "trailers", "Season Trailer.mkv"), oneSeason.Extra("Season Trailer", ExtraKind.Trailers));
        Assert.Equal(In("Awesome TV Show (2024)", "interviews", "The Cast.mkv"), severalSeasons.Extra("The Cast", ExtraKind.Interviews));
    }

    [Theory]
    [InlineData(1, 1, null, 1, 1, null)]
    [InlineData(12, 104, null, 12, 104, null)]
    [InlineData(1, 1, 2, 1, 1, 2)]
    [InlineData(0, 3, null, 0, 3, null)]
    public void Jellyfin_reads_the_episode_numbers_back(int season, int episode, int? last, int readSeason, int readEpisode, int? readLast)
    {
        // From Emby.Naming/Common/NamingOptions.cs (jellyfin/jellyfin at 27d2979, 2026-12-15): the
        // first EpisodeExpression, and the last MultipleEpisodeExpression.
        var single = new Regex(@".*(\\|\/)(?<seriesname>((?![Ss]([0-9]+)[][ ._-]*[Ee]([0-9]+))[^\\\/])*)?[Ss](?<seasonnumber>[0-9]+)[][ ._-]*[Ee](?<epnumber>[0-9]+)([^\\/]*)$");
        var multiple = new Regex(@".*(\\|\/)(?<seriesname>[^\\\/]*)[sS](?<seasonnumber>[0-9]{1,4})[xX\.]?[eE](?<epnumber>[0-9]{1,3})(-[xX]?[eE]?(?<endingepnumber>[0-9]{1,3}))+[^\\\/]*$");
        var path = new EpisodeLayout("/tv/Awesome TV Show (2024)", MediaServerProfile.Jellyfin)
            .Episode(new EpisodeNumber(season, episode, last), "The Pilot, Part 2").Replace('\\', '/');

        var match = last is null ? single.Match(path) : multiple.Match(path);
        Assert.True(match.Success, path);
        Assert.Equal(readSeason, int.Parse(match.Groups["seasonnumber"].Value));
        Assert.Equal(readEpisode, int.Parse(match.Groups["epnumber"].Value));
        if (readLast is not null)
            Assert.Equal(readLast, int.Parse(match.Groups["endingepnumber"].Value));
    }

    // ---- Emby ----

    [Fact]
    public void Emby_episodes_follow_its_guide()
    {
        // emby.media/support/articles/TV-Naming.html: "show name S01E01 Episode Name.ext", and
        // "S01E02-E03 episode name.ext" for two episodes in one file.
        var layout = new EpisodeLayout(Show("Glee (2009)"), MediaServerProfile.Emby);

        Assert.Equal(In("Glee (2009)", "Season 01", "Glee (2009) S01E01 Pilot.mkv"), layout.Episode(new EpisodeNumber(1, 1), "Pilot"));
        Assert.Equal(In("Glee (2009)", "Season 01", "Glee (2009) S01E02-E03 Showmance.mkv"), layout.Episode(new EpisodeNumber(1, 2, 3), "Showmance"));
        Assert.Equal(In("Glee (2009)", "Season 00", "Glee (2009) S00E01.mkv"), layout.Episode(new EpisodeNumber(0, 1), null));
    }

    [Fact]
    public void Emby_extras_go_in_the_season_or_the_show()
    {
        // Its examples: "Fawlty Towers/interviews" and "Season 2/specials".
        var oneSeason = new EpisodeLayout(Show("Fawlty Towers (1975)"), MediaServerProfile.Emby, extrasSeason: 2);
        var severalSeasons = new EpisodeLayout(Show("Fawlty Towers (1975)"), MediaServerProfile.Emby);

        Assert.Equal(In("Fawlty Towers (1975)", "Season 02", "behind the scenes", "On Set.mkv"), oneSeason.Extra("On Set", ExtraKind.BehindTheScenes));
        Assert.Equal(In("Fawlty Towers (1975)", "interviews", "John.mkv"), severalSeasons.Extra("John", ExtraKind.Interviews));
        Assert.Equal(In("Fawlty Towers (1975)", "extras", "Title 7.mkv"), severalSeasons.Extra("Title 7", ExtraKind.Other));
    }

    // ---- Plex ----

    [Fact]
    public void Plex_episodes_follow_its_guide()
    {
        // "Naming and organizing your TV show files":
        // "/Band of Brothers (2001)/Season 01/Band of Brothers (2001) - s01e01 - Currahee.mkv",
        // "sXXeYY-eZZ" for several episodes, and specials in "Season 00".
        var layout = new EpisodeLayout(Show("Band of Brothers (2001)"), MediaServerProfile.Plex);

        Assert.Equal(In("Band of Brothers (2001)", "Season 01", "Band of Brothers (2001) - S01E01 - Currahee.mkv"), layout.Episode(new EpisodeNumber(1, 1), "Currahee"));
        Assert.Equal(In("Band of Brothers (2001)", "Season 02", "Band of Brothers (2001) - S02E18-E19.mkv"), layout.Episode(new EpisodeNumber(2, 18, 19), null));
        Assert.Equal(In("Band of Brothers (2001)", "Season 00", "Band of Brothers (2001) - S00E13 - Making Of.mkv"), layout.Episode(new EpisodeNumber(0, 13), "Making Of"));
    }

    [Fact]
    public void Plex_extras_always_go_with_the_show()
    {
        // "TV Show (Release Date)/Extra_Directory_Type/Descriptive_name.ext"; Plex Web doesn't show season extras.
        var layout = new EpisodeLayout(Show("Band of Brothers (2001)"), MediaServerProfile.Plex, extrasSeason: 1);

        Assert.Null(layout.ExtrasSeason);
        Assert.Equal(In("Band of Brothers (2001)", "Featurettes", "Special Effects.mkv"), layout.Extra("Special Effects", ExtraKind.Featurettes));
        Assert.Equal(In("Band of Brothers (2001)", "Trailers", "Trailer 1.mkv"), layout.Extra("Trailer 1", ExtraKind.Trailers));
    }

    // ---- Kodi ----

    [Fact]
    public void Kodi_episodes_follow_its_wiki()
    {
        // kodi.wiki "Naming video files/TV shows": "Angel (1999) S01E01E02E04.mkv" for several episodes in one file.
        var layout = new EpisodeLayout(Show("Angel (1999)"), MediaServerProfile.Kodi);

        Assert.Equal(In("Angel (1999)", "Season 01", "Angel (1999) S01E01 City of.mkv"), layout.Episode(new EpisodeNumber(1, 1), "City of"));
        Assert.Equal(In("Angel (1999)", "Season 01", "Angel (1999) S01E01E02.mkv"), layout.Episode(new EpisodeNumber(1, 1, 2), null));
        Assert.Equal(In("Angel (1999)", "Season 00", "Angel (1999) S00E01.mkv"), layout.Episode(new EpisodeNumber(0, 1), null));
    }

    [Fact]
    public void Kodi_keeps_a_shows_extras_in_its_extras_folder_and_says_it_doesnt_show_them()
    {
        var layout = new EpisodeLayout(Show("Angel (1999)"), MediaServerProfile.Kodi, extrasSeason: 1);

        Assert.Equal(In("Angel (1999)", "Extras", "Making Angel.mkv"), layout.Extra("Making Angel", ExtraKind.BehindTheScenes));
        Assert.NotNull(MediaServerProfile.Kodi.TvExtrasNote);
    }

    [Theory]
    [InlineData(1, 1, null, new[] { 1 })]
    [InlineData(2, 9, 11, new[] { 9, 10, 11 })]
    public void Kodi_reads_every_episode_number_back(int season, int episode, int? last, int[] expected)
    {
        // From xbmc/settings/AdvancedSettings.cpp (Omega): the first m_tvshowEnumRegExps entry, then
        // m_tvshowMultiPartEnumRegExp on what follows, both case-insensitive (CVideoInfoScanner).
        var first = new Regex(@"s([0-9]+)[ ._x-]*e([0-9]+(?:(?:[a-i]|\.[1-9])(?![0-9]))?)([^\\/]*)$", RegexOptions.IgnoreCase);
        var more = new Regex(@"^[-_ex]+([0-9]+(?:(?:[a-i]|\.[1-9])(?![0-9]))?)", RegexOptions.IgnoreCase);
        var name = Path.GetFileName(new EpisodeLayout("/tv/Angel (1999)", MediaServerProfile.Kodi)
            .Episode(new EpisodeNumber(season, episode, last), "Darla"));

        var match = first.Match(name);
        Assert.True(match.Success, name);
        Assert.Equal(season, int.Parse(match.Groups[1].Value));
        var found = new List<int> { int.Parse(match.Groups[2].Value) };
        var rest = match.Groups[3].Value;
        for (var m = more.Match(rest); m.Success; m = more.Match(rest))
        {
            found.Add(int.Parse(m.Groups[1].Value));
            rest = rest[m.Length..];
        }

        Assert.Equal(expected, found);
    }

    // ---- All ----

    [Theory]
    [MemberData(nameof(Servers))]
    public void Two_titles_given_the_same_number_both_keep_a_name(MediaServer server)
    {
        var layout = new EpisodeLayout(Show("Example Show (2005)"), MediaServerProfile.For(server));

        var first = layout.Episode(new EpisodeNumber(1, 3), "Fog Signal");
        var second = layout.Episode(new EpisodeNumber(1, 3), "Fog Signal");

        Assert.NotEqual(first, second);
        Assert.EndsWith(" (2).mkv", second);
    }

    [Theory]
    [MemberData(nameof(Servers))]
    public void Episode_titles_are_made_safe_as_file_names(MediaServer server)
    {
        var name = Path.GetFileName(new EpisodeLayout(Show("Example Show (2005)"), MediaServerProfile.For(server))
            .Episode(new EpisodeNumber(1, 2), "Who? What: Why/How"));

        Assert.DoesNotContain('?', name);
        Assert.DoesNotContain('/', name);
        Assert.Contains("Who What - WhyHow", name);
    }

    public static TheoryData<MediaServer> Servers() => new(Enum.GetValues<MediaServer>());
}
