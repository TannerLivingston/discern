using System.Net;
using System.Text.RegularExpressions;

namespace Extras.Core.DvdCompare;

/// <summary>
/// Looks films up on dvdcompare.net. Ported from DVDExtrasRenamer's DvdDotComClient, with
/// one shared HttpClient, errors surfaced instead of swallowed, and an on-disk cache of
/// comparison pages so repeat lookups don't hit the site (it refuses rapid requests).
/// </summary>
public sealed partial class DvdCompareClient : IDisposable
{
    private static readonly Uri BaseUri = new("https://www.dvdcompare.net/comparisons/");
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(7);

    private readonly HttpClient _http;
    private readonly string? _cacheDirectory;

    [GeneratedRegex(@"^(?:/comparisons/)?film\.php\?fid=(\d+)$")]
    private static partial Regex FilmHref();

    /// <param name="cacheDirectory">Where to keep fetched comparison pages; null disables caching.</param>
    /// <param name="handler">For tests; defaults to a handler with automatic decompression.</param>
    public DvdCompareClient(string? cacheDirectory = null, HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            BaseAddress = BaseUri,
            Timeout = TimeSpan.FromSeconds(30),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("DvdExtrasRipper/0.1");
        _cacheDirectory = cacheDirectory;
    }

    /// <summary>Searches by title. A leading "The", "A" or "An" is dropped (see <see cref="FilmTitle.ToSearchQuery"/>).</summary>
    public async Task<IReadOnlyList<DvdCompareSearchResult>> SearchAsync(string title, CancellationToken cancellationToken = default)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["title_search"] = FilmTitle.ToSearchQuery(title),
            ["director_search"] = "",
            ["year_search"] = "",
            ["country_search"] = "",
            ["company_search"] = "",
            ["edition_search"] = "",
            ["and_or"] = "and",
        });

        var html = await SendAsync(() => _http.PostAsync("adv_search_results.php", form, cancellationToken), cancellationToken);
        return DvdCompareParser.ParseSearchResults(html);
    }

    /// <summary>Fetches a comparison page (cached for a week) and parses its editions and extras.</summary>
    /// <param name="href">A link from a search result, e.g. "film.php?fid=61330".</param>
    public async Task<IReadOnlyList<DvdRelease>> GetReleasesAsync(string href, CancellationToken cancellationToken = default)
    {
        // Only follow links to dvdcompare's own film pages.
        var match = FilmHref().Match(href.Trim());
        if (!match.Success)
            throw new DvdCompareException($"Unexpected dvdcompare link: {href}");

        var filmId = match.Groups[1].Value;
        var cachePath = _cacheDirectory is null ? null : Path.Combine(_cacheDirectory, $"film-{filmId}.html");

        if (cachePath is not null && File.Exists(cachePath)
            && File.GetLastWriteTimeUtc(cachePath) > DateTime.UtcNow - CacheLifetime)
        {
            return DvdCompareParser.ParseReleases(await File.ReadAllTextAsync(cachePath, cancellationToken));
        }

        var html = await SendAsync(() => _http.GetAsync($"film.php?fid={filmId}", cancellationToken), cancellationToken);
        var releases = DvdCompareParser.ParseReleases(html);

        // Cache only pages that parsed, so an error page is never kept.
        if (cachePath is not null && releases.Count > 0)
        {
            Directory.CreateDirectory(_cacheDirectory!);
            await File.WriteAllTextAsync(cachePath, html, cancellationToken);
        }

        return releases;
    }

    private static async Task<string> SendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await send();
        }
        catch (TaskCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DvdCompareException("dvdcompare.net took too long to answer. Try again in a moment.", e);
        }
        catch (HttpRequestException e)
        {
            throw new DvdCompareException($"Couldn't reach dvdcompare.net ({e.Message}). Check the internet connection.", e);
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                throw new DvdCompareException(
                    "dvdcompare.net is refusing requests for now. It does this after several lookups in quick succession. Wait a few minutes and try again.");
            }

            if (!response.IsSuccessStatusCode)
                throw new DvdCompareException($"dvdcompare.net returned an error: {(int)response.StatusCode} {response.ReasonPhrase}.");

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
    }

    public void Dispose() => _http.Dispose();
}
