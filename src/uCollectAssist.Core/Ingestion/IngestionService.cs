using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Llama;
using uCollectAssist.Core.Rag;

namespace uCollectAssist.Core.Ingestion;

/// <param name="SourceId">null = every enabled source.</param>
/// <param name="Force">Re-embed pages even when their content has not changed (e.g. after changing chunk size).</param>
public sealed record IngestionJob(long? SourceId, bool Force);

/// <summary>Background worker that crawls sources, chunks and embeds pages, and stores them in SQLite. One job at a time.</summary>
public sealed class IngestionService(
    Database db,
    Crawler crawler,
    LlamaEmbedder embedder,
    VectorIndex index,
    IngestionStatus status,
    ILogger<IngestionService> logger) : BackgroundService
{
    private readonly Channel<IngestionJob> _queue = Channel.CreateUnbounded<IngestionJob>();
    private int _queued;

    public void Enqueue(IngestionJob job)
    {
        _queue.Writer.TryWrite(job);
        status.SetQueued(Interlocked.Increment(ref _queued));
        status.Log(job.SourceId is { } id ? $"Queued source #{id}{(job.Force ? " (full rebuild)" : "")}" : $"Queued all sources{(job.Force ? " (full rebuild)" : "")}");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            status.SetQueued(Interlocked.Decrement(ref _queued));
            var sources = job.SourceId is { } id
                ? db.GetSource(id) is { } one ? [one] : []
                : db.GetSources().Where(s => s.Enabled).ToList();

            var ct = status.Begin(job.SourceId is null ? "All sources" : sources.FirstOrDefault()?.Name ?? "Source", stoppingToken);
            crawler.ResetRobotsCache();
            try
            {
                foreach (var source in sources)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        await IngestSourceAsync(source, job.Force, ct);
                    }
                    catch (OperationCanceledException)
                    {
                        db.SetSourceStatus(source.Id, "Cancelled", crawled: false);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        db.SetSourceStatus(source.Id, $"Failed: {ex.Message}", crawled: false);
                        throw;
                    }
                }
                status.Log("Indexing finished.");
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                status.Log("Indexing was cancelled.", "warn");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Indexing failed");
                status.Log($"Indexing failed: {ex.Message}", "error");
            }
            finally
            {
                index.Invalidate();
                status.End();
            }
        }
    }

    private async Task IngestSourceAsync(Source source, bool force, CancellationToken ct)
    {
        status.SetSource(source.Name);
        status.Log($"Source \"{source.Name}\": {source.Url} ({source.Mode})");
        db.SetSourceStatus(source.Id, "Running", crawled: false);

        var rag = db.GetSetting<RagSettings>(SettingKeys.Rag);
        var prefix = UrlTools.EffectivePrefix(source.Url, source.IncludePrefix);
        var excludes = UrlTools.ParseList(source.ExcludePatterns);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failed = 0;
        var gone = new List<string>();
        var discoveryComplete = true;

        bool InScope(Uri u) => UrlTools.IsInScope(u, prefix, excludes) && UrlTools.LooksLikePage(u);

        async Task<FetchResult?> ProcessAsync(Uri url)
        {
            if (!await crawler.IsAllowedAsync(url, ct))
            {
                status.Log($"Blocked by robots.txt: {url}", "warn");
                return null;
            }
            status.SetUrl(url.ToString());
            var fetched = await crawler.FetchPageAsync(url, ct);
            if (!fetched.Ok)
            {
                if (fetched.Gone) gone.Add(url.ToString());
                else failed++;
                status.Count(PageOutcome.Failed);
                status.Log($"{fetched.Error}: {url}", "warn");
                return fetched;
            }
            seen.Add(fetched.Url.ToString());
            seen.Add(url.ToString());
            var outcome = await IndexPageAsync(source, fetched, rag, force, ct);
            status.Count(outcome);
            return fetched;
        }

        switch (source.Mode)
        {
            case CrawlMode.SinglePage:
                status.AddTotal(1);
                await ProcessAsync(UrlTools.Normalize(new Uri(source.Url)));
                break;

            case CrawlMode.Sitemap:
            {
                var urls = (await crawler.ReadSitemapAsync(source, m => status.Log(m), ct))
                    .Where(InScope).Take(source.MaxPages).ToList();
                if (urls.Count == 0)
                {
                    discoveryComplete = false;
                    status.Log("The sitemap had no pages in scope. Check the URL / include prefix, or use Crawl mode.", "warn");
                }
                status.AddTotal(urls.Count);
                status.Log($"{urls.Count} pages in scope");
                foreach (var url in urls)
                {
                    ct.ThrowIfCancellationRequested();
                    await ProcessAsync(url);
                }
                break;
            }

            case CrawlMode.Crawl:
            {
                var start = UrlTools.Normalize(new Uri(source.Url));
                var queued = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start.ToString() };
                var queue = new Queue<(Uri Url, int Depth)>([(start, 0)]);
                status.AddTotal(1);
                var pages = 0;
                while (queue.Count > 0 && pages < source.MaxPages)
                {
                    ct.ThrowIfCancellationRequested();
                    var (url, depth) = queue.Dequeue();
                    pages++;
                    var fetched = await ProcessAsync(url);
                    if (fetched?.Html is null || depth >= source.MaxDepth) continue;

                    var page = ContentExtractor.Extract(fetched.Html, fetched.Url, null);
                    foreach (var link in page.Links.Where(InScope))
                    {
                        if (!queued.Add(link.ToString())) continue;
                        queue.Enqueue((link, depth + 1));
                        status.AddTotal(1);
                    }
                }
                if (queue.Count > 0)
                {
                    discoveryComplete = false;
                    status.Log($"Stopped at the page limit ({source.MaxPages}); {queue.Count} links were not visited.", "warn");
                }
                break;
            }
        }

        // Remove pages that returned 404/410. Pages that simply were not found this time are only removed
        // after a complete, error-free run, so a partial or failing crawl never deletes good data.
        var removeUrls = gone.ToList();
        if (discoveryComplete && failed == 0)
            removeUrls.AddRange(db.GetDocumentUrls(source.Id).Where(u => !seen.Contains(u)));
        var removed = removeUrls.Count > 0 ? db.DeleteDocuments(source.Id, removeUrls.Distinct()) : 0;
        if (removed > 0)
        {
            status.AddRemoved(removed);
            status.Log($"Removed {removed} pages that no longer exist");
        }

        var summary = failed > 0 ? $"Done with {failed} errors" : "OK";
        db.SetSourceStatus(source.Id, summary, crawled: true);
        status.Log($"Source \"{source.Name}\" finished: {summary}");
    }

    private async Task<PageOutcome> IndexPageAsync(Source source, FetchResult fetched, RagSettings rag, bool force, CancellationToken ct)
    {
        var url = fetched.Url.ToString();
        try
        {
            var page = ContentExtractor.Extract(fetched.Html!, fetched.Url, source.ContentSelector);
            var text = page.PlainText;
            if (text.Length < 50)
            {
                status.Log($"Skipped (no content): {url}", "warn");
                return PageOutcome.Skipped;
            }

            // The hash covers the chunking settings too, so changing them re-embeds pages.
            var hash = Hash($"{rag.ChunkSize}|{rag.ChunkOverlap}|{page.Title}|{text}");
            var existing = db.GetDocument(source.Id, url);
            if (!force && existing is { ChunkCount: > 0 } && existing.ContentHash == hash)
            {
                db.TouchDocument(existing.Id);
                return PageOutcome.Unchanged;
            }

            var chunks = Chunker.Split(page.Sections, rag.ChunkSize, rag.ChunkOverlap);
            var vectors = await embedder.EmbedDocumentsAsync(chunks.Select(c => c.EmbeddingText(page.Title)).ToList(), ct);

            var doc = new Document { SourceId = source.Id, Url = url, Title = page.Title, ContentHash = hash, CharCount = text.Length };
            db.SaveDocument(doc, chunks.Select((c, i) => (new Chunk { Ordinal = c.Ordinal, Heading = c.Heading, Text = c.Text }, vectors[i])).ToList());

            status.Log($"{(existing is null ? "Added" : "Updated")} ({chunks.Count} chunks): {page.Title}");
            return existing is null ? PageOutcome.Added : PageOutcome.Updated;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            status.Log($"Failed to index {url}: {ex.Message}", "error");
            return PageOutcome.Failed;
        }
    }

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
