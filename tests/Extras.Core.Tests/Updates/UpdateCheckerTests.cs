using System.Net;
using Extras.Core.Updates;

namespace Extras.Core.Tests.Updates;

public class UpdateCheckerTests : IDisposable
{
    private static readonly string LatestRelease =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "github-latest-release.json"));

    private readonly string _cache = Directory.CreateTempSubdirectory("discern-update-check-").FullName;
    private DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    public void Dispose() => Directory.Delete(_cache, recursive: true);

    private UpdateChecker Checker(FakeHandler handler, string current) =>
        new(new HttpClient(handler), _cache, current, () => _now) { LatestUrl = "https://api.example.test/latest" };

    [Fact]
    public void Reads_githubs_latest_release()
    {
        var release = UpdateChecker.Parse(LatestRelease);

        Assert.Equal("0.1.0", release.Version);
        Assert.Equal("v0.1.0", release.Tag);
        Assert.Equal("https://github.com/TannerLivingston/discern/releases/tag/v0.1.0", release.PageUrl);
        Assert.Equal(7, release.Assets.Count);
        Assert.Equal("https://github.com/TannerLivingston/discern/releases/download/v0.1.0/discern-windows-x64.zip",
            release.Assets["discern-windows-x64.zip"]);
        Assert.Contains(Updater.ChecksumsFile, release.Assets.Keys);
    }

    [Theory]
    [InlineData("0.0.9", true)]
    [InlineData("0.1.0", false)]
    [InlineData("0.2.0", false)]
    [InlineData("0.1.0-beta.1", true)]
    public async Task Says_if_the_latest_release_is_newer(string current, bool newer)
    {
        var result = await Checker(new FakeHandler(LatestRelease), current).CheckAsync(force: false, CancellationToken.None);

        Assert.Null(result.Problem);
        Assert.Equal(newer, result.Newer is not null);
    }

    [Fact]
    public async Task Asks_at_most_once_a_day()
    {
        var handler = new FakeHandler(LatestRelease);

        var first = await Checker(handler, "0.0.9").CheckAsync(force: false, CancellationToken.None);
        _now += TimeSpan.FromHours(23);
        var later = await Checker(handler, "0.0.9").CheckAsync(force: false, CancellationToken.None);

        Assert.Equal(1, handler.Requests);
        // The remembered answer keeps everything needed to update.
        Assert.Equal(first.Newer!.Assets, later.Newer!.Assets);
        Assert.Equal(first.Newer.PageUrl, later.Newer.PageUrl);
        Assert.Equal("0.1.0", later.Newer!.Version);

        _now += TimeSpan.FromHours(2);
        await Checker(handler, "0.0.9").CheckAsync(force: false, CancellationToken.None);
        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task Remembers_the_answer_across_versions()
    {
        var handler = new FakeHandler(LatestRelease);
        await Checker(handler, "0.0.9").CheckAsync(force: false, CancellationToken.None);

        // Once updated to 0.1.0, the remembered answer no longer counts as newer.
        var afterUpdate = await Checker(handler, "0.1.0").CheckAsync(force: false, CancellationToken.None);

        Assert.Equal(1, handler.Requests);
        Assert.Null(afterUpdate.Newer);
    }

    [Fact]
    public async Task Discern_update_always_asks()
    {
        var handler = new FakeHandler(LatestRelease);

        await Checker(handler, "0.0.9").CheckAsync(force: false, CancellationToken.None);
        await Checker(handler, "0.0.9").CheckAsync(force: true, CancellationToken.None);

        Assert.Equal(2, handler.Requests);
    }

    [Fact]
    public async Task Offline_at_the_start_is_quiet_and_keeps_the_last_answer()
    {
        await Checker(new FakeHandler(LatestRelease), "0.0.9").CheckAsync(force: false, CancellationToken.None);
        _now += TimeSpan.FromDays(3);

        var offline = await Checker(FakeHandler.Offline(), "0.0.9").CheckAsync(force: false, CancellationToken.None);

        Assert.Equal("0.1.0", offline.Newer?.Version);
        Assert.StartsWith("Couldn't check for updates", offline.Problem);
    }

    [Fact]
    public async Task Offline_with_no_answer_yet_finds_nothing()
    {
        var offline = await Checker(FakeHandler.Offline(), "0.0.9").CheckAsync(force: true, CancellationToken.None);

        Assert.Null(offline.Newer);
        Assert.NotNull(offline.Problem);
    }

    [Fact]
    public async Task A_slow_answer_is_given_up_on()
    {
        var checker = new UpdateChecker(new HttpClient(new FakeHandler(LatestRelease) { Delay = TimeSpan.FromSeconds(30) }), _cache, "0.0.9", () => _now)
        {
            LatestUrl = "https://api.example.test/latest",
            TimeLimit = TimeSpan.FromMilliseconds(100),
        };

        var result = await checker.CheckAsync(force: false, CancellationToken.None);

        Assert.Null(result.Newer);
        Assert.Contains("didn't answer in time", result.Problem);
    }

    [Fact]
    public async Task No_release_yet_is_not_a_problem()
    {
        var result = await Checker(new FakeHandler("{}", HttpStatusCode.NotFound), "0.1.0").CheckAsync(force: true, CancellationToken.None);

        Assert.Null(result.Newer);
        Assert.Null(result.Problem);
    }

    [Fact]
    public async Task A_damaged_cache_file_is_ignored()
    {
        var handler = new FakeHandler(LatestRelease);
        var checker = Checker(handler, "0.0.9");
        File.WriteAllText(checker.CachePath, "{ not json");

        var result = await checker.CheckAsync(force: false, CancellationToken.None);

        Assert.Equal(1, handler.Requests);
        Assert.Equal("0.1.0", result.Newer?.Version);
    }

    [Fact]
    public void The_client_names_only_the_app_and_its_version()
    {
        using var client = UpdateChecker.CreateHttpClient("0.1.0");
        using var unusual = UpdateChecker.CreateHttpClient("not a version!");

        Assert.Equal("Discern/0.1.0", client.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Equal("Discern/dev", unusual.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Equal(Timeout.InfiniteTimeSpan, client.Timeout);
    }

    [Fact]
    public async Task Asks_githubs_api_for_its_json()
    {
        var handler = new FakeHandler(LatestRelease);

        await Checker(handler, "0.1.0").CheckAsync(force: true, CancellationToken.None);

        Assert.Contains("application/vnd.github+json", handler.LastAccept);
    }

    internal sealed class FakeHandler(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        private bool _offline;

        public int Requests { get; private set; }
        public string LastAccept { get; private set; } = "";
        public TimeSpan Delay { get; init; }

        public static FakeHandler Offline() => new("") { _offline = true };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            LastAccept = request.Headers.Accept.ToString();
            if (_offline)
                throw new HttpRequestException("No such host is known.");
            if (Delay > TimeSpan.Zero)
                await Task.Delay(Delay, cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
