using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Extras.Core.Matching;

namespace Extras.Core.TvMaze;

/// <summary>A show on TVmaze.</summary>
/// <param name="Year">The year it first aired, from its premiere date.</param>
/// <param name="Network">Its TV network or streaming service, e.g. "CBS", to tell shows of the same name apart.</param>
public sealed record TvMazeShow(int Id, string Name, int? Year, string? Network, string? Status);

/// <summary>One of a show's seasons on TVmaze.</summary>
/// <param name="Id">TVmaze's id for the season, used to fetch its episodes.</param>
/// <param name="EpisodeCount">How many episodes it has, when TVmaze knows.</param>
public sealed record TvMazeSeason(int Id, int Number, int? EpisodeCount, int? Year);

/// <summary>One episode on TVmaze.</summary>
/// <param name="Number">Its number in the season; null for specials, which TVmaze doesn't number.</param>
/// <param name="Type">"regular", "significant_special" or "insignificant_special".</param>
/// <param name="RuntimeMinutes">The broadcast slot's length, not the episode's own.</param>
public sealed record TvMazeEpisode(int Season, int? Number, string Name, string Type, int? RuntimeMinutes)
{
    public bool IsRegular => Number is not null && Type.Equals("regular", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A TVmaze lookup failed, with a message fit to show the user.</summary>
public sealed class TvMazeException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Looks TV shows up on TVmaze (api.tvmaze.com), a free episode guide with no key needed. Its
/// data is shared under CC BY-SA, which asks for TVmaze to be credited: the app says where
/// episode names came from wherever it shows them. Answers are kept on disk for a day, and
/// requests are spaced out to stay well inside TVmaze's limit (at least 20 calls every 10 seconds
/// per address); if TVmaze says to slow down (429), the app waits and tries again.
/// </summary>
public sealed class TvMazeClient : IDisposable
{
    /// <summary>The credit TVmaze's licence asks for, shown with its names.</summary>
    public const string Credit = "Show and episode names from TVmaze (tvmaze.com), shared under CC BY-SA.";

    private static readonly Uri BaseUri = new("https://api.tvmaze.com/");
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(1);
    private static readonly TimeSpan Spacing = TimeSpan.FromMilliseconds(500);
    private const int Retries = 2;

    private readonly HttpClient _http;
    private readonly string? _cacheDirectory;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequest = DateTime.MinValue;

    /// <param name="cacheDirectory">Where to keep answers; null disables caching.</param>
    /// <param name="handler">For tests; defaults to a handler with automatic decompression.</param>
    /// <param name="delay">For tests: how to wait between requests and before a retry.</param>
    public TvMazeClient(string? cacheDirectory = null, HttpMessageHandler? handler = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            BaseAddress = BaseUri,
            Timeout = TimeSpan.FromSeconds(20),
        };
        // A generic name for the app, as for dvdcompare and TheDiscDB: nothing about the user.
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Discern/0.1");
        _cacheDirectory = cacheDirectory;
        _delay = delay ?? Task.Delay;
    }

    /// <summary>Shows whose names match <paramref name="query"/>, best match first.</summary>
    public async Task<IReadOnlyList<TvMazeShow>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0)
            return [];
        return await GetAsync($"search/shows?q={Uri.EscapeDataString(text)}", $"tvmaze-search-{Key(text)}.json", ParseSearch, cancellationToken);
    }

    /// <summary>The show's seasons, in order.</summary>
    public Task<IReadOnlyList<TvMazeSeason>> SeasonsAsync(int showId, CancellationToken cancellationToken = default) =>
        GetAsync($"shows/{showId}/seasons", $"tvmaze-show-{showId}-seasons.json", ParseSeasons, cancellationToken);

    /// <summary>The season's episodes, specials included, in order.</summary>
    public Task<IReadOnlyList<TvMazeEpisode>> EpisodesAsync(int seasonId, CancellationToken cancellationToken = default) =>
        GetAsync($"seasons/{seasonId}/episodes", $"tvmaze-season-{seasonId}-episodes.json", ParseEpisodes, cancellationToken);

    /// <summary>The season's numbered episodes as a guide to name a disc's titles by.</summary>
    public static IReadOnlyList<GuideEpisode> ToGuide(IEnumerable<TvMazeEpisode> episodes) =>
        episodes
            .Where(e => e.IsRegular)
            .Select(e => new GuideEpisode(e.Season, e.Number!.Value, e.Name, e.RuntimeMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null))
            .ToList();

    public static IReadOnlyList<TvMazeShow> ParseSearch(string json) =>
        Read(json, root => Items(root)
            .Select(result => Property(result, "show"))
            .OfType<JsonElement>()
            .Where(show => Number(show, "id") is not null)
            .Select(show => new TvMazeShow(
                Number(show, "id")!.Value,
                Text(show, "name"),
                YearOf(Text(show, "premiered")),
                NetworkOf(show),
                NullIfEmpty(Text(show, "status"))))
            .ToList());

    public static IReadOnlyList<TvMazeSeason> ParseSeasons(string json) =>
        Read(json, root => Items(root)
            .Where(season => Number(season, "id") is not null && Number(season, "number") is not null)
            .Select(season => new TvMazeSeason(
                Number(season, "id")!.Value,
                Number(season, "number")!.Value,
                Number(season, "episodeOrder"),
                YearOf(Text(season, "premiereDate"))))
            .ToList());

    public static IReadOnlyList<TvMazeEpisode> ParseEpisodes(string json) =>
        Read(json, root => Items(root)
            .Where(episode => Number(episode, "season") is not null)
            .Select(episode => new TvMazeEpisode(
                Number(episode, "season")!.Value,
                Number(episode, "number"),
                Text(episode, "name").Trim(),
                Text(episode, "type") is { Length: > 0 } type ? type : "regular",
                Number(episode, "runtime")))
            .ToList());

    private async Task<IReadOnlyList<T>> GetAsync<T>(string path, string cacheName, Func<string, IReadOnlyList<T>> parse, CancellationToken cancellationToken)
    {
        var cachePath = _cacheDirectory is null ? null : Path.Combine(_cacheDirectory, cacheName);
        if (cachePath is not null && File.Exists(cachePath)
            && File.GetLastWriteTimeUtc(cachePath) > DateTime.UtcNow - CacheLifetime)
        {
            try
            {
                var cached = parse(await File.ReadAllTextAsync(cachePath, cancellationToken));
                if (cached.Count > 0)
                    return cached;
            }
            catch (TvMazeException)
            {
                // A damaged cache file is fetched again.
            }
        }

        var json = await SendAsync(path, cancellationToken);
        var parsed = parse(json);

        // Keep only answers with something in them: a show that's missing may be added any day.
        if (cachePath is not null && parsed.Count > 0)
        {
            Directory.CreateDirectory(_cacheDirectory!);
            await File.WriteAllTextAsync(cachePath, json, cancellationToken);
        }

        return parsed;
    }

    private async Task<string> SendAsync(string path, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                var wait = _lastRequest + Spacing - DateTime.UtcNow;
                if (wait > TimeSpan.Zero)
                    await _delay(wait, cancellationToken);
                _lastRequest = DateTime.UtcNow;

                HttpResponseMessage response;
                try
                {
                    response = await _http.GetAsync(path, cancellationToken);
                }
                catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TvMazeException("TVmaze took too long to answer. Try again in a moment.", e);
                }
                catch (HttpRequestException e)
                {
                    throw new TvMazeException($"Couldn't reach TVmaze ({e.Message}). Check the internet connection.", e);
                }

                using (response)
                {
                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        if (attempt >= Retries)
                            throw new TvMazeException("TVmaze is busy and asked the app to slow down. Wait a minute and try again.");
                        await _delay(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5), cancellationToken);
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                        throw new TvMazeException($"TVmaze returned an error: {(int)response.StatusCode} {response.ReasonPhrase}.");
                    return await response.Content.ReadAsStringAsync(cancellationToken);
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static IReadOnlyList<T> Read<T>(string json, Func<JsonElement, IReadOnlyList<T>> read)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return read(document.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            throw new TvMazeException("TVmaze sent an answer the app couldn't read.", e);
        }
    }

    /// <summary>A short, safe file name for a search: the same for "Example Show" and "example show".</summary>
    private static string Key(string query) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(query.ToLowerInvariant())))[..16].ToLowerInvariant();

    private static string? NetworkOf(JsonElement show) =>
        (Property(show, "network") ?? Property(show, "webChannel")) is { ValueKind: JsonValueKind.Object } channel
            ? NullIfEmpty(Text(channel, "name"))
            : null;

    private static int? YearOf(string date) =>
        date.Length >= 4 && int.TryParse(date[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var year) ? year : null;

    private static IEnumerable<JsonElement> Items(JsonElement root) =>
        root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : [];

    private static JsonElement? Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    private static string Text(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } s ? s.GetString() ?? "" : "";

    private static int? Number(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var value) ? value : null;

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }
}
