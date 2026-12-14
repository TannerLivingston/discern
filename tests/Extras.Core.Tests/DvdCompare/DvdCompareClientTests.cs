using System.Net;
using Extras.Core.DvdCompare;

namespace Extras.Core.Tests.DvdCompare;

public sealed class DvdCompareClientTests : IDisposable
{
    private readonly string _cacheDirectory = Directory.CreateTempSubdirectory("dvdcompare-cache-").FullName;

    public void Dispose() => Directory.Delete(_cacheDirectory, recursive: true);

    [Fact]
    public async Task Search_posts_the_title_without_its_leading_article()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, SamplePages.SearchResults);
        using var client = new DvdCompareClient(handler: handler);

        var results = await client.SearchAsync("The Example");

        Assert.Equal(2, results.Count);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://www.dvdcompare.net/comparisons/adv_search_results.php", request.Uri);
        Assert.Contains("title_search=Example&", request.Body);
    }

    [Fact]
    public async Task Film_pages_are_cached_after_the_first_fetch()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, SamplePages.FilmPage);
        using var client = new DvdCompareClient(_cacheDirectory, handler);

        var first = await client.GetReleasesAsync("film.php?fid=111");
        var second = await client.GetReleasesAsync("film.php?fid=111");

        Assert.Single(handler.Requests);
        Assert.Equal(first.Select(r => r.Name), second.Select(r => r.Name));
        Assert.True(File.Exists(Path.Combine(_cacheDirectory, "film-111.html")));
    }

    [Fact]
    public async Task Pages_without_extras_are_not_cached()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "<html>Something went wrong</html>");
        using var client = new DvdCompareClient(_cacheDirectory, handler);

        Assert.Empty(await client.GetReleasesAsync("film.php?fid=5"));
        Assert.Empty(Directory.GetFiles(_cacheDirectory));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Refused_requests_explain_the_rate_limit(HttpStatusCode status)
    {
        using var client = new DvdCompareClient(handler: new FakeHandler(status, "denied"));

        var error = await Assert.ThrowsAsync<DvdCompareException>(() => client.SearchAsync("Example"));

        Assert.Contains("Wait a few minutes", error.Message);
    }

    [Fact]
    public async Task Server_errors_are_reported()
    {
        using var client = new DvdCompareClient(handler: new FakeHandler(HttpStatusCode.InternalServerError, ""));

        var error = await Assert.ThrowsAsync<DvdCompareException>(() => client.SearchAsync("Example"));

        Assert.Contains("500", error.Message);
    }

    [Theory]
    [InlineData("https://elsewhere.example/film.php?fid=1")]
    [InlineData("film.php?fid=1&x=../../etc")]
    [InlineData("../secret")]
    public async Task Only_dvdcompare_film_links_are_followed(string href)
    {
        var handler = new FakeHandler(HttpStatusCode.OK, SamplePages.FilmPage);
        using var client = new DvdCompareClient(handler: handler);

        await Assert.ThrowsAsync<DvdCompareException>(() => client.GetReleasesAsync(href));
        Assert.Empty(handler.Requests);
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
