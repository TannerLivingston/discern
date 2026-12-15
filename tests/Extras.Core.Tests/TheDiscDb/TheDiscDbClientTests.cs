using System.Net;
using Extras.Core.TheDiscDb;

namespace Extras.Core.Tests.TheDiscDb;

public sealed class TheDiscDbClientTests : IDisposable
{
    /// <summary>TheDiscDB's real answer for the E.T. 40th anniversary 4K disc (December 2026).</summary>
    internal static readonly string EtAnswer = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "et-4k-thediscdb.json"));

    internal const string EtHash = "48638510CBEE2467839F26252379A5F9";

    private const string NotFound = """{"data":{"mediaItems":{"nodes":[]}}}""";

    private static readonly DiscFingerprint EtFingerprint = new(EtHash, null, "Blu-ray", 548);

    private readonly string _cacheDirectory = Directory.CreateTempSubdirectory("thediscdb-cache-").FullName;

    public void Dispose() => Directory.Delete(_cacheDirectory, recursive: true);

    [Fact]
    public void Reads_the_disc_with_the_fingerprint_and_leaves_the_films_other_discs_out()
    {
        var disc = Assert.Single(TheDiscDbClient.Parse(EtAnswer, [EtHash]));

        Assert.Equal("E.T. the Extra-Terrestrial (1982)", disc.Film.DisplayName);
        Assert.Equal("Movie", disc.MediaType);
        Assert.False(disc.IsSeries);
        Assert.Equal("2022 4K", disc.Release);
        Assert.Equal(2, disc.DiscNumber);
        Assert.Equal("4K", disc.DiscName);
        Assert.Equal("UHD", disc.Format);
        Assert.Equal("2022 4K release, disc 2 (4K)", disc.Describe);
        Assert.Equal(86, disc.Titles.Count);

        var film = Assert.Single(disc.Titles, t => t.IsMainMovie);
        Assert.Equal("00800.mpls", film.SourceFile);
        Assert.Equal(new TimeSpan(1, 54, 29), film.Duration);
        Assert.Equal(58360129536, film.SizeBytes);
        Assert.Equal("E.T. The Extra-Terrestrial", film.Name);

        var trailer = Assert.Single(disc.Titles, t => t.Name == "Theatrical Trailer");
        Assert.Equal(KnownTitle.TrailerType, trailer.ItemType);
        Assert.Equal("00148.m2ts", trailer.SourceFile);
        Assert.Contains(disc.Titles, t => !t.IsNamed);
    }

    [Fact]
    public void Hashes_match_in_any_letter_case()
    {
        Assert.Single(TheDiscDbClient.Parse(EtAnswer, [EtHash.ToLowerInvariant()]));
        Assert.Empty(TheDiscDbClient.Parse(EtAnswer, ["00000000000000000000000000000000"]));
    }

    [Theory]
    [InlineData("""{"errors":[{"message":"Field 'nope' does not exist"}]}""", "Field 'nope' does not exist")]
    [InlineData("<html>Bad gateway</html>", "couldn't read")]
    public void A_bad_answer_is_reported_in_plain_words(string answer, string expected)
    {
        var error = Assert.Throws<TheDiscDbException>(() => TheDiscDbClient.Parse(answer, [EtHash]));

        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public async Task Asks_by_the_discs_hashes_and_keeps_a_found_disc_for_next_time()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, EtAnswer);
        using var client = new TheDiscDbClient(_cacheDirectory, handler);

        var first = await client.FindAsync(EtFingerprint);
        var second = await client.FindAsync(EtFingerprint);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://thediscdb.com/graphql", request.Uri);
        Assert.Contains(EtHash, request.Body);
        Assert.Contains("contentHash", request.Body);
        Assert.Equal(first.Single().Film, second.Single().Film);
        Assert.True(File.Exists(Path.Combine(_cacheDirectory, $"thediscdb-{EtHash}.json")));
    }

    [Fact]
    public async Task A_disc_it_doesnt_know_is_asked_about_again_next_time()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, NotFound);
        using var client = new TheDiscDbClient(_cacheDirectory, handler);

        Assert.Empty(await client.FindAsync(EtFingerprint));
        Assert.Empty(await client.FindAsync(EtFingerprint));

        Assert.Equal(2, handler.Requests.Count);
        Assert.Empty(Directory.GetFiles(_cacheDirectory));
    }

    [Fact]
    public async Task A_server_error_is_reported_in_plain_words()
    {
        using var client = new TheDiscDbClient(handler: new FakeHandler(HttpStatusCode.BadGateway, "<html>Bad gateway</html>"));

        var error = await Assert.ThrowsAsync<TheDiscDbException>(() => client.FindAsync(EtFingerprint));

        Assert.Contains("502", error.Message);
    }

    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Uri, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.ToString(), content));
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
