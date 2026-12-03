using System.Net;
using System.Xml.Linq;
using uCollectAssist.Core.Data;

namespace uCollectAssist.Core.Ingestion;

public sealed record FetchResult(Uri Url, HttpStatusCode Status, string? Html, string? Error)
{
    public bool Ok => Html is not null;
    public bool Gone => Status is HttpStatusCode.NotFound or HttpStatusCode.Gone;
}

/// <summary>Fetches pages, reads sitemaps and robots.txt. Link-following itself lives in <see cref="IngestionService"/>.</summary>
public sealed class Crawler(HttpClient http)
{
    public const string UserAgent = "uCollectAssist/1.0 (+knowledge-base indexer)";

    private readonly Dictionary<string, List<string>> _robots = new(StringComparer.OrdinalIgnoreCase);

    public async Task<FetchResult> FetchPageAsync(Uri url, CancellationToken ct)
    {
        try
        {
            using var resp = await http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
                return new FetchResult(url, resp.StatusCode, null, $"HTTP {(int)resp.StatusCode}");

            var mediaType = resp.Content.Headers.ContentType?.MediaType ?? "text/html";
            if (!mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
                return new FetchResult(url, resp.StatusCode, null, $"Not HTML ({mediaType})");

            // Follow redirects to the final URL so documents are stored under their canonical address.
            var finalUrl = resp.RequestMessage?.RequestUri is { } u ? UrlTools.Normalize(u) : url;
            return new FetchResult(finalUrl, resp.StatusCode, await resp.Content.ReadAsStringAsync(ct), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new FetchResult(url, 0, null, ex.Message);
        }
    }

    /// <summary>
    /// Reads the sitemap for a source: the source URL itself when it ends in .xml, otherwise /sitemap.xml on its host.
    /// Sitemap index files are followed one level deep.
    /// </summary>
    public async Task<List<Uri>> ReadSitemapAsync(Source source, Action<string> log, CancellationToken ct)
    {
        var start = new Uri(source.Url);
        var sitemapUrl = start.AbsolutePath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
            ? start
            : new Uri(start, "/sitemap.xml");

        var urls = new List<Uri>();
        var pending = new Queue<(Uri Url, int Level)>([(sitemapUrl, 0)]);
        while (pending.Count > 0)
        {
            var (url, level) = pending.Dequeue();
            log($"Reading sitemap {url}");
            string xml;
            try
            {
                xml = await http.GetStringAsync(url, ct);
            }
            catch (HttpRequestException ex)
            {
                log($"Sitemap not available: {url} ({ex.Message})");
                continue;
            }

            var root = XDocument.Parse(xml).Root;
            if (root is null) continue;
            XNamespace ns = root.Name.Namespace;

            if (root.Name.LocalName == "sitemapindex")
            {
                if (level >= 2) continue;
                foreach (var loc in root.Elements(ns + "sitemap").Select(e => e.Element(ns + "loc")?.Value))
                    if (Uri.TryCreate(loc?.Trim(), UriKind.Absolute, out var child)) pending.Enqueue((child, level + 1));
            }
            else
            {
                foreach (var loc in root.Elements(ns + "url").Select(e => e.Element(ns + "loc")?.Value))
                    if (Uri.TryCreate(loc?.Trim(), UriKind.Absolute, out var page)) urls.Add(UrlTools.Normalize(page));
            }
        }
        return urls.Distinct().ToList();
    }

    /// <summary>Simple robots.txt check: Disallow rules under "User-agent: *".</summary>
    public async Task<bool> IsAllowedAsync(Uri url, CancellationToken ct)
    {
        var host = url.GetLeftPart(UriPartial.Authority);
        if (!_robots.TryGetValue(host, out var disallow))
        {
            disallow = [];
            try
            {
                var text = await http.GetStringAsync(new Uri(new Uri(host), "/robots.txt"), ct);
                var applies = false;
                foreach (var raw in text.Split('\n'))
                {
                    var line = raw.Split('#')[0].Trim();
                    if (line.StartsWith("User-agent:", StringComparison.OrdinalIgnoreCase))
                        applies = line[11..].Trim() == "*";
                    else if (applies && line.StartsWith("Disallow:", StringComparison.OrdinalIgnoreCase))
                    {
                        var path = line[9..].Trim();
                        if (path.Length > 0) disallow.Add(path);
                    }
                }
            }
            catch (HttpRequestException)
            {
                // no robots.txt: everything allowed
            }
            _robots[host] = disallow;
        }
        var pathAndQuery = url.PathAndQuery;
        return !disallow.Any(d => pathAndQuery.StartsWith(d, StringComparison.Ordinal));
    }

    public void ResetRobotsCache() => _robots.Clear();
}
