using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Extras.Core.DvdCompare;

namespace Extras.Core.TheDiscDb;

/// <summary>
/// Looks a disc up on TheDiscDB (thediscdb.com), a community database that records, for a
/// specific disc, what each title is: the film, each extra by name, deleted scenes, trailers.
/// It finds the disc by its <see cref="DiscFingerprint"/>, so there's no searching or guessing.
/// Uses the same public GraphQL endpoint as TheDiscDB's own site; no key is needed.
/// </summary>
public sealed class TheDiscDbClient : IDisposable
{
    private static readonly Uri Endpoint = new("https://thediscdb.com/graphql");
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(7);

    /// <summary>Films whose releases include a disc with one of the given hashes.</summary>
    private const string Query = """
        query ($hashes: [String]) {
          mediaItems(where: { releases: { some: { discs: { some: { contentHash: { in: $hashes } } } } } }, first: 10) {
            nodes {
              title
              year
              type
              releases {
                title
                discs {
                  index
                  name
                  format
                  contentHash
                  titles { index sourceFile segmentMap duration size itemType description season episode }
                }
              }
            }
          }
        }
        """;

    /// <summary>Films whose title contains some text, ignoring capitals, with every disc of every release.</summary>
    private const string SearchQuery = """
        query ($title: String) {
          mediaItems(where: { title: { contains: $title }, type: { eq: "Movie" } }, first: 10) {
            nodes {
              title
              year
              type
              releases {
                title
                discs {
                  index
                  name
                  format
                  contentHash
                  titles { index sourceFile segmentMap duration size itemType description season episode }
                }
              }
            }
          }
        }
        """;

    private readonly HttpClient _http;
    private readonly string? _cacheDirectory;

    /// <param name="cacheDirectory">Where to keep answers for discs it knows; null disables caching.</param>
    /// <param name="handler">For tests; defaults to a handler with automatic decompression.</param>
    public TheDiscDbClient(string? cacheDirectory = null, HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            // A first stop before dvdcompare, so it mustn't hold the user up for long.
            Timeout = TimeSpan.FromSeconds(15),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Discern/0.1");
        _cacheDirectory = cacheDirectory;
    }

    /// <summary>
    /// The entries for this exact disc: usually one, but a disc sold in several releases (or under
    /// two films) is listed once for each. Empty if TheDiscDB doesn't have the disc yet.
    /// </summary>
    public async Task<IReadOnlyList<KnownDisc>> FindAsync(DiscFingerprint fingerprint, CancellationToken cancellationToken = default)
    {
        var cachePath = _cacheDirectory is null ? null : Path.Combine(_cacheDirectory, $"thediscdb-{fingerprint.ContentHash}.json");
        if (cachePath is not null && File.Exists(cachePath)
            && File.GetLastWriteTimeUtc(cachePath) > DateTime.UtcNow - CacheLifetime)
        {
            var cached = Parse(await File.ReadAllTextAsync(cachePath, cancellationToken), fingerprint.Hashes);
            if (cached.Count > 0)
                return cached;
        }

        var json = await SendAsync(new { query = Query, variables = new { hashes = fingerprint.Hashes } }, cancellationToken);
        var found = Parse(json, fingerprint.Hashes);

        // Keep only answers that found the disc: a disc that's missing may be added any day.
        if (cachePath is not null && found.Count > 0)
        {
            Directory.CreateDirectory(_cacheDirectory!);
            await File.WriteAllTextAsync(cachePath, json, cancellationToken);
        }

        return found;
    }

    /// <summary>
    /// Every disc of the films whose title contains <paramref name="title"/> (capitals ignored),
    /// for when there's no disc to fingerprint, e.g. files ripped earlier: their lengths and sizes
    /// can be matched against each disc's titles instead (see <see cref="Matching.TheDiscDbMatcher.MatchFiles"/>).
    /// Not cached, since it's a search. Empty if nothing matches.
    /// </summary>
    public async Task<IReadOnlyList<KnownDisc>> SearchAsync(string title, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title))
            return [];
        var json = await SendAsync(new { query = SearchQuery, variables = new { title = title.Trim() } }, cancellationToken);
        return Parse(json, hashes: null);
    }

    /// <summary>Reads TheDiscDB's answer, keeping only the discs with one of <paramref name="hashes"/> (every disc if null).</summary>
    public static IReadOnlyList<KnownDisc> Parse(string json, IReadOnlyCollection<string>? hashes)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                var message = errors[0].TryGetProperty("message", out var m) ? m.GetString() : null;
                throw new TheDiscDbException($"TheDiscDB couldn't answer ({message ?? "no reason given"}).");
            }

            var found = new List<KnownDisc>();
            foreach (var item in Array(Descend(root, "data", "mediaItems", "nodes")))
            {
                var film = new FilmTitle(Text(item, "title"), Number(item, "year"), null);
                foreach (var release in Array(Property(item, "releases")))
                {
                    foreach (var disc in Array(Property(release, "discs")))
                    {
                        var hash = Text(disc, "contentHash");
                        if (hashes is not null && !hashes.Contains(hash, StringComparer.OrdinalIgnoreCase))
                            continue;

                        var titles = Array(Property(disc, "titles")).Select(ReadTitle).ToList();
                        found.Add(new KnownDisc(
                            film,
                            Text(item, "type"),
                            Text(release, "title"),
                            Number(disc, "index") ?? 1,
                            Text(disc, "name"),
                            Text(disc, "format"),
                            hash.ToUpperInvariant(),
                            titles));
                    }
                }
            }

            // The same disc can appear twice in one release's listing.
            return found.DistinctBy(d => (d.Film, d.Release, d.DiscNumber)).ToList();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            throw new TheDiscDbException("TheDiscDB sent an answer Discern couldn't read.", e);
        }
    }

    private static KnownTitle ReadTitle(JsonElement title)
    {
        var length = Text(title, "duration");
        if (!Durations.TryParse(length, out var duration))
            TimeSpan.TryParse(length, System.Globalization.CultureInfo.InvariantCulture, out duration);

        return new KnownTitle(
            Number(title, "index") ?? -1,
            Text(title, "sourceFile"),
            Text(title, "segmentMap"),
            duration,
            Property(title, "size") is { ValueKind: JsonValueKind.Number } size ? size.GetInt64() : 0,
            Text(title, "itemType"),
            Text(title, "description").Trim(),
            NullIfEmpty(Text(title, "season")),
            NullIfEmpty(Text(title, "episode")));
    }

    private async Task<string> SendAsync(object request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsJsonAsync(Endpoint, request, cancellationToken);
        }
        catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TheDiscDbException("TheDiscDB took too long to answer.", e);
        }
        catch (HttpRequestException e)
        {
            throw new TheDiscDbException($"Couldn't reach TheDiscDB ({e.Message}).", e);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new TheDiscDbException($"TheDiscDB returned an error: {(int)response.StatusCode} {response.ReasonPhrase}.");
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
    }

    private static JsonElement? Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    private static JsonElement? Descend(JsonElement element, params string[] names)
    {
        JsonElement? current = element;
        foreach (var name in names)
            current = current is { } c ? Property(c, name) : null;
        return current;
    }

    private static IEnumerable<JsonElement> Array(JsonElement? element) =>
        element is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static string Text(JsonElement element, string name) =>
        Property(element, name) switch
        {
            { ValueKind: JsonValueKind.String } s => s.GetString() ?? "",
            { ValueKind: JsonValueKind.Number } n => n.GetRawText(),
            _ => "",
        };

    private static int? Number(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var value) ? value : null;

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    public void Dispose() => _http.Dispose();
}
