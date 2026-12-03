using Microsoft.Extensions.Logging;

namespace uCollectAssist.Core.Ingestion;

/// <summary>Live progress of the indexing worker, shown in the admin panel.</summary>
public sealed class IngestionStatus(ILogger<IngestionStatus> logger)
{
    private readonly Lock _lock = new();
    private readonly LinkedList<LogLine> _log = new();
    private CancellationTokenSource? _jobCts;

    public sealed record LogLine(DateTime At, string Level, string Message);

    public sealed record Snapshot(
        bool Running, string? Job, string? CurrentSource, string? CurrentUrl, int Processed, int Total,
        int Added, int Updated, int Unchanged, int Failed, int Removed, DateTime? StartedAt, DateTime? FinishedAt,
        int Queued, IReadOnlyList<LogLine> Log);

    public bool Running { get; private set; }
    private string? _job, _currentSource, _currentUrl;
    private int _processed, _total, _added, _updated, _unchanged, _failed, _removed, _queued;
    private DateTime? _startedAt, _finishedAt;

    public Snapshot Get(int logLines = 100)
    {
        lock (_lock)
        {
            return new Snapshot(Running, _job, _currentSource, _currentUrl, _processed, _total,
                _added, _updated, _unchanged, _failed, _removed, _startedAt, _finishedAt, _queued,
                _log.Reverse().Take(logLines).ToList());
        }
    }

    internal CancellationToken Begin(string job, CancellationToken stopping)
    {
        lock (_lock)
        {
            Running = true;
            _job = job;
            _currentSource = _currentUrl = null;
            _processed = _total = _added = _updated = _unchanged = _failed = _removed = 0;
            _startedAt = DateTime.UtcNow;
            _finishedAt = null;
            _jobCts = CancellationTokenSource.CreateLinkedTokenSource(stopping);
            return _jobCts.Token;
        }
    }

    internal void End()
    {
        lock (_lock)
        {
            Running = false;
            _currentUrl = null;
            _finishedAt = DateTime.UtcNow;
            _jobCts?.Dispose();
            _jobCts = null;
        }
    }

    /// <summary>Stops the job that is running now.</summary>
    public void CancelCurrent()
    {
        lock (_lock) _jobCts?.Cancel();
    }

    internal void SetQueued(int n) { lock (_lock) _queued = n; }
    internal void SetSource(string name) { lock (_lock) _currentSource = name; }
    internal void SetUrl(string url) { lock (_lock) _currentUrl = url; }
    internal void AddTotal(int n) { lock (_lock) _total += n; }

    internal void Count(PageOutcome outcome)
    {
        lock (_lock)
        {
            _processed++;
            switch (outcome)
            {
                case PageOutcome.Added: _added++; break;
                case PageOutcome.Updated: _updated++; break;
                case PageOutcome.Unchanged: _unchanged++; break;
                case PageOutcome.Failed: _failed++; break;
            }
        }
    }

    internal void AddRemoved(int n) { lock (_lock) _removed += n; }

    public void Log(string message, string level = "info")
    {
        lock (_lock)
        {
            _log.AddLast(new LogLine(DateTime.UtcNow, level, message));
            while (_log.Count > 500) _log.RemoveFirst();
        }
        // Problems also go to the app log, so they are not lost once the panel's log scrolls.
        if (level == "error") logger.LogError("{Message}", message);
        else if (level == "warn") logger.LogWarning("{Message}", message);
    }
}

internal enum PageOutcome { Added, Updated, Unchanged, Skipped, Failed }
