using System.Net;
using Extras.Core.TvMaze;

namespace Extras.Core.Tests.TvMaze;

/// <summary>
/// The TVmaze client, against saved answers shaped like TVmaze's real ones (fields and nesting
/// copied from api.tvmaze.com in December 2026) for a made-up show. No live calls.
/// </summary>
public sealed class TvMazeClientTests : IDisposable
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tvmaze", name));

    internal static readonly string Search = Fixture("search-quillfeather.json");
    internal static readonly string Seasons = Fixture("seasons-90001.json");
    internal static readonly string Episodes = Fixture("episodes-95002.json");

    private readonly string _cacheDirectory = Directory.CreateTempSubdirectory("tvmaze-cache-").FullName;
    private readonly List<TimeSpan> _waits = [];

    public void Dispose() => Directory.Delete(_cacheDirectory, recursive: true);

    private Task Wait(TimeSpan time, CancellationToken _)
    {
        _waits.Add(time);
        return Task.CompletedTask;
    }

    [Fact]
    public void Reads_search_results_with_their_year_and_network_or_streaming_service()
    {
        var shows = TvMazeClient.ParseSearch(Search);

        Assert.Equal(3, shows.Count);
        Assert.Equal(new TvMazeShow(90001, "Quillfeather Bay", 2011, "Example Network", "Ended"), shows[0]);
        Assert.Equal(new TvMazeShow(90002, "Quillfeather Bay", 2023, "Example Stream", "Running"), shows[1]);
        Assert.Null(shows[2].Year);
        Assert.Null(shows[2].Network);
    }

    [Fact]
    public void Reads_seasons_including_ones_without_dates_or_episode_counts()
    {
        var seasons = TvMazeClient.ParseSeasons(Seasons);

        Assert.Equal([1, 2, 3], seasons.Select(s => s.Number));
        Assert.Equal(new TvMazeSeason(95002, 2, 10, 2012), seasons[1]);
        Assert.Null(seasons[2].EpisodeCount);
        Assert.Null(seasons[2].Year);
    }

    [Fact]
    public void Reads_episodes_and_leaves_unnumbered_specials_out_of_the_guide()
    {
        var episodes = TvMazeClient.ParseEpisodes(Episodes);

        Assert.Equal(11, episodes.Count);
        var special = Assert.Single(episodes, e => !e.IsRegular);
        Assert.Equal("significant_special", special.Type);
        Assert.Null(special.Number);

        var guide = TvMazeClient.ToGuide(episodes);
        Assert.Equal(Enumerable.Range(1, 10), guide.Select(g => g.Number));
        Assert.Equal("The Keeper's Log", guide[1].Name);
        Assert.All(guide, g => Assert.Equal(2, g.Season));
        Assert.Equal(TimeSpan.FromMinutes(60), guide[0].Runtime);
    }

    [Theory]
    [InlineData("<html>Bad gateway</html>")]
    [InlineData("{\"name\":")]
    public void An_unreadable_answer_is_reported_in_plain_words(string answer)
    {
        var error = Assert.Throws<TvMazeException>(() => TvMazeClient.ParseSearch(answer));

        Assert.Contains("couldn't read", error.Message);
    }

    [Fact]
    public void An_answer_that_isnt_a_list_has_nothing_in_it()
    {
        Assert.Empty(TvMazeClient.ParseSeasons("""{"name":"Not Found","message":"","code":0,"status":404}"""));
    }

    [Fact]
    public async Task Asks_the_right_addresses_with_a_generic_user_agent()
    {
        var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath switch
        {
            "/search/shows" => (HttpStatusCode.OK, Search),
            "/shows/90001/seasons" => (HttpStatusCode.OK, Seasons),
            "/seasons/95002/episodes" => (HttpStatusCode.OK, Episodes),
            _ => (HttpStatusCode.NotFound, "{}"),
        });
        using var client = new TvMazeClient(handler: handler, delay: Wait);

        Assert.Equal(3, (await client.SearchAsync("Quillfeather Bay & Co")).Count);
        Assert.Equal(3, (await client.SeasonsAsync(90001)).Count);
        Assert.Equal(11, (await client.EpisodesAsync(95002)).Count);

        Assert.Equal("https://api.tvmaze.com/search/shows?q=Quillfeather%20Bay%20%26%20Co", handler.Requests[0].RequestUri!.AbsoluteUri);
        Assert.All(handler.Requests, r => Assert.Equal("Discern/0.1", r.Headers.UserAgent.ToString()));
    }

    [Fact]
    public async Task Keeps_answers_for_next_time_but_not_empty_ones()
    {
        var handler = new FakeHandler(request => request.RequestUri!.Query.Contains("nothing")
            ? (HttpStatusCode.OK, "[]")
            : (HttpStatusCode.OK, Search));

        using (var client = new TvMazeClient(_cacheDirectory, handler, Wait))
        {
            await client.SearchAsync("Quillfeather Bay");
            await client.SearchAsync("nothing here");
        }

        using (var again = new TvMazeClient(_cacheDirectory, handler, Wait))
        {
            Assert.Equal(3, (await again.SearchAsync("quillfeather bay")).Count);
            Assert.Empty(await again.SearchAsync("nothing here"));
        }

        // The show search was answered from the cache the second time; the empty one was asked again.
        Assert.Equal(3, handler.Requests.Count);
        Assert.Single(Directory.GetFiles(_cacheDirectory));
    }

    [Fact]
    public async Task Waits_and_tries_again_when_TVmaze_says_to_slow_down()
    {
        var calls = 0;
        var handler = new FakeHandler(_ => ++calls < 3 ? (HttpStatusCode.TooManyRequests, "") : (HttpStatusCode.OK, Seasons));
        using var client = new TvMazeClient(handler: handler, delay: Wait);

        var seasons = await client.SeasonsAsync(90001);

        Assert.Equal(3, seasons.Count);
        Assert.Equal(3, calls);
        Assert.Equal(2, _waits.Count(w => w == TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Gives_up_in_plain_words_if_TVmaze_stays_busy()
    {
        using var client = new TvMazeClient(handler: new FakeHandler(_ => (HttpStatusCode.TooManyRequests, "")), delay: Wait);

        var error = await Assert.ThrowsAsync<TvMazeException>(() => client.SeasonsAsync(90001));

        Assert.Contains("slow down", error.Message);
    }

    [Fact]
    public async Task Spaces_requests_out()
    {
        using var client = new TvMazeClient(handler: new FakeHandler(_ => (HttpStatusCode.OK, Seasons)), delay: Wait);

        await client.SeasonsAsync(90001);
        await client.SeasonsAsync(90001);

        // The second request waits for the rest of the half-second gap after the first.
        Assert.Single(_waits);
        Assert.InRange(_waits[0], TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task An_error_is_reported_in_plain_words()
    {
        using var client = new TvMazeClient(handler: new FakeHandler(_ => (HttpStatusCode.BadGateway, "<html></html>")), delay: Wait);

        var error = await Assert.ThrowsAsync<TvMazeException>(() => client.SearchAsync("Quillfeather Bay"));

        Assert.Contains("502", error.Message);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, (HttpStatusCode Status, string Body)> reply) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var (status, body) = reply(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
