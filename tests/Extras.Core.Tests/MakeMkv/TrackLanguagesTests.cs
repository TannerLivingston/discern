using System.Xml.Linq;
using Extras.Core.MakeMkv;
using Extras.Core.Settings;

namespace Extras.Core.Tests.MakeMkv;

public class TrackLanguagesTests
{
    /// <summary>The film on the real E.T. 4K disc: English, Spanish and French audio and subtitles.</summary>
    private static async Task<DiscTitle> EtFilmAsync()
    {
        var lines = await File.ReadAllLinesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "et-4k-scan.txt"));
        var scan = await new MakeMkvClient(new FakeMakeMkv { Reply = _ => lines }).ScanAsync(0, null, CancellationToken.None);
        return scan.Disc.Titles.Single(t => t.Index == 7);
    }

    private static DiscTitle Title(params DiscTrack[] tracks) =>
        new(1, TimeSpan.FromMinutes(10), 1, 0, "00001.m2ts", "1", "", null, [new DiscTrack(TrackKind.Video, "", "", "", 0, 0), .. tracks]);

    private static DiscTrack Audio(string code) => new(TrackKind.Audio, code, code, "", 192_000, 0);

    private static DiscTrack Subtitles(string code) => new(TrackKind.Subtitles, code, code, "", 0, 0);

    [Fact]
    public async Task The_scan_reads_each_track()
    {
        var film = await EtFilmAsync();

        var audio = film.Tracks.Where(t => t.Kind == TrackKind.Audio).ToList();
        Assert.Equal(["eng", "eng", "eng", "spa", "fra"], audio.Select(t => t.LanguageCode));
        Assert.Equal("Spanish", audio[3].LanguageName);
        Assert.Equal(768_000, audio[3].BitsPerSecond);
        Assert.Equal(1_500_000, audio[1].BitsPerSecond);
        Assert.True(audio[1].IsDerived); // the DTS core MakeMKV makes from the lossless track
        Assert.Equal(10, film.Tracks.Count(t => t.Kind == TrackKind.Subtitles));
        Assert.Equal(5, film.Tracks.Count(t => t.Kind == TrackKind.Subtitles && t.IsForcedOnly));
        Assert.Equal(TrackKind.Video, film.Tracks[0].Kind);
    }

    [Fact]
    public void Keeping_everything_leaves_MakeMKV_to_choose()
    {
        Assert.Null(TrackLanguages.All.SelectionRuleFor(Title(Audio("eng"), Audio("fra"))));
        Assert.Same(TrackLanguages.All, TrackLanguages.Preferred([]));
        Assert.Same(TrackLanguages.All, TrackLanguages.Preferred(null));
    }

    [Fact]
    public async Task Preferred_languages_keep_their_audio_and_subtitles_and_drop_the_rest()
    {
        var film = await EtFilmAsync();

        var rule = TrackLanguages.Preferred(["eng"]).SelectionRuleFor(film);

        Assert.Equal("-sel:all,+sel:video,+sel:audio&(nolang|single|eng),+sel:subtitle&(eng),-sel:(havemulti|havecore),-sel:mvcvideo", rule);
    }

    [Fact]
    public async Task Either_code_for_a_language_matches_and_the_rule_uses_the_discs()
    {
        var film = await EtFilmAsync();

        var rule = TrackLanguages.Preferred(["eng", "fre"]).SelectionRuleFor(film);

        Assert.Contains("+sel:audio&(nolang|single|eng|fra)", rule);
        Assert.Contains("+sel:subtitle&(eng|fra)", rule);
        Assert.True(LanguageCodes.Same("ger", "deu"));
        Assert.Equal("German", LanguageCodes.Name("ger"));
    }

    [Fact]
    public void A_title_with_none_of_the_languages_keeps_its_audio_but_no_subtitles()
    {
        var korean = Title(Audio("kor"), Audio("kor"), Subtitles("kor"));

        var rule = TrackLanguages.Preferred(["eng"]).SelectionRuleFor(korean);

        Assert.Contains(",+sel:audio,", rule);
        Assert.DoesNotContain("subtitle", rule);
    }

    [Fact]
    public void Separate_choices_for_audio_and_subtitles()
    {
        var title = Title(Audio("eng"), Audio("spa"), Subtitles("eng"), Subtitles("spa"));

        Assert.DoesNotContain("subtitle", new TrackLanguages(["eng"], []).SelectionRuleFor(title));
        Assert.Contains("+sel:subtitle,", new TrackLanguages(["eng"], null).SelectionRuleFor(title));
        Assert.Contains(",+sel:audio,", new TrackLanguages(null, ["spa"]).SelectionRuleFor(title));
    }

    [Fact]
    public async Task Leaving_out_dubs_estimates_the_space_saved()
    {
        var film = await EtFilmAsync();

        // Spanish and French, 768 Kb/s each for 1:54:29. The lossless English track has no stated bitrate.
        var expected = (long)(2 * 768_000 / 8.0 * film.Duration.TotalSeconds);
        Assert.Equal(expected, TrackLanguages.Preferred(["eng"]).BytesSaved(film));
        Assert.Equal(0, TrackLanguages.All.BytesSaved(film));
        Assert.True(TrackLanguages.Preferred(["eng"]).Keeps(film, film.Tracks.First(t => t.Kind == TrackKind.Audio)));
        Assert.False(TrackLanguages.Preferred(["eng"]).LeavesOutUnmeasuredAudio(film));
        Assert.True(TrackLanguages.Preferred(["spa"]).LeavesOutUnmeasuredAudio(film)); // the lossless English track
    }

    [Fact]
    public void The_profile_is_valid_XML_with_the_rule_in_every_track_setting()
    {
        const string rule = "-sel:all,+sel:audio&(nolang|single|eng)";

        var profile = XDocument.Parse(TrackLanguages.Profile(rule));

        var selections = profile.Descendants("output").Select(o => (string?)o.Attribute("defaultSelection")).ToList();
        Assert.Equal(3, selections.Count);
        Assert.All(selections, s => Assert.Equal(rule, s));
    }

    [Fact]
    public async Task A_rip_with_a_rule_passes_MakeMKV_a_profile()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"profile-{Guid.NewGuid():N}");
        try
        {
            var fake = new FakeMakeMkv { Reply = _ => FakeMakeMkv.RipSucceeded };
            var client = new MakeMkvClient(fake) { ProfileFolder = folder };

            var result = await client.RipTitleAsync(0, 3, "/x", null, CancellationToken.None, "-sel:all,+sel:video");

            var arguments = fake.Calls.Single();
            Assert.Equal($"--profile={client.ProfilePath}", arguments[arguments.ToList().IndexOf("mkv") - 1]);
            Assert.Contains("defaultSelection=\"-sel:all,+sel:video\"", await File.ReadAllTextAsync(client.ProfilePath));
            Assert.Contains(result.Output, l => l.Contains("-sel:all,+sel:video"));

            await client.RipTitleAsync(0, 3, "/x", null, CancellationToken.None);
            Assert.DoesNotContain(fake.Calls[1], a => a.StartsWith("--profile"));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Preferred_languages_are_saved()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"settings-{Guid.NewGuid():N}");
        try
        {
            var store = new SettingsStore(directory);
            Assert.True(store.Load().TrackLanguages.KeepsAll);

            store.Save(new AppSettings { PreferredLanguages = ["eng", "fra"] });

            var loaded = new SettingsStore(directory).Load();
            Assert.Equal(["eng", "fra"], loaded.PreferredLanguages);
            Assert.Equal(["eng", "fra"], loaded.TrackLanguages.Subtitles);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
