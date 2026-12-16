using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Extras.Core.Updates;

/// <summary>A published release: its version ("0.2.0"), page, and download address for each file.</summary>
public sealed record ReleaseInfo(string Version, string Tag, string PageUrl, IReadOnlyDictionary<string, string> Assets);

/// <summary>The newer release, if there is one, and what went wrong if the check couldn't be made.</summary>
public sealed record UpdateCheck(ReleaseInfo? Newer, string? Problem);

/// <summary>
/// Asks GitHub for Discern's latest release, at most once a day unless forced, remembering the
/// answer in the cache folder. Never slows the start by more than a few seconds, and stays
/// quiet when offline.
/// </summary>
public sealed class UpdateChecker(HttpClient http, string cacheDirectory, string currentVersion, Func<DateTimeOffset>? now = null)
{
    public const string Repository = "TannerLivingston/discern";
    public const string DefaultLatestUrl = $"https://api.github.com/repos/{Repository}/releases/latest";

    public static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);
    public static readonly TimeSpan DefaultTimeLimit = TimeSpan.FromSeconds(3);

    private static readonly JsonSerializerOptions CacheJson = new() { WriteIndented = true };
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);

    /// <summary>GitHub's latest-release address. DISCERN_UPDATE_URL replaces it, for testing an update against a local copy.</summary>
    public string LatestUrl { get; init; } = Environment.GetEnvironmentVariable("DISCERN_UPDATE_URL") is { Length: > 0 } url ? url : DefaultLatestUrl;

    /// <summary>How long the check may hold up the start.</summary>
    public TimeSpan TimeLimit { get; init; } = DefaultTimeLimit;

    public string CachePath => Path.Combine(cacheDirectory, "update-check.json");

    /// <summary>
    /// A client for the check and the download. GitHub's API needs a User-Agent: this one names
    /// only the app and its version. No overall time limit, since the download can take minutes;
    /// the check sets its own.
    /// </summary>
    public static HttpClient CreateHttpClient(string version)
    {
        var http = new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Discern", ProductInfoHeaderValue.TryParse($"Discern/{version}", out _) ? version : "dev"));
        return http;
    }

    public async Task<UpdateCheck> CheckAsync(bool force, CancellationToken cancellationToken)
    {
        var cached = ReadCache();
        if (!force && cached is not null && _now() - cached.CheckedAt < CheckEvery)
            return new UpdateCheck(NewerOf(cached.Latest), null);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeLimit);
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await http.SendAsync(request, timeout.Token);

            // No release published yet.
            var latest = response.StatusCode == HttpStatusCode.NotFound
                ? null
                : Parse(await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(timeout.Token));
            WriteCache(new CachedCheck(_now(), latest));
            return new UpdateCheck(NewerOf(latest), null);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or KeyNotFoundException or InvalidOperationException
                                  || e is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            var reason = e is OperationCanceledException ? "GitHub didn't answer in time" : e.Message;
            return new UpdateCheck(force ? null : NewerOf(cached?.Latest), $"Couldn't check for updates: {reason}.");
        }
    }

    private ReleaseInfo? NewerOf(ReleaseInfo? release) =>
        release is not null && AppVersion.IsNewer(release.Version, currentVersion) ? release : null;

    /// <summary>Reads GitHub's release JSON: tag_name, html_url and each asset's name and browser_download_url.</summary>
    public static ReleaseInfo Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? throw new JsonException("The release has no tag.");
        var assets = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root.TryGetProperty("assets", out var list))
            foreach (var asset in list.EnumerateArray())
                if (asset.GetProperty("name").GetString() is { } name && asset.GetProperty("browser_download_url").GetString() is { } url)
                    assets[name] = url;
        var page = root.TryGetProperty("html_url", out var html) ? html.GetString() ?? "" : "";
        return new ReleaseInfo(tag.TrimStart('v', 'V'), tag, page, assets);
    }

    private sealed record CachedCheck(DateTimeOffset CheckedAt, ReleaseInfo? Latest);

    private CachedCheck? ReadCache()
    {
        try
        {
            return File.Exists(CachePath) ? JsonSerializer.Deserialize<CachedCheck>(File.ReadAllText(CachePath), CacheJson) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private void WriteCache(CachedCheck check)
    {
        try
        {
            Directory.CreateDirectory(cacheDirectory);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(check, CacheJson));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not remembering the answer only means checking again next time.
        }
    }
}
