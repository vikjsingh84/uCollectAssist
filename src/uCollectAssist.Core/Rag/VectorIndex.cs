using System.Numerics;
using uCollectAssist.Core.Data;

namespace uCollectAssist.Core.Rag;

/// <summary>
/// In-memory copy of all chunk embeddings, searched by brute-force cosine similarity
/// (vectors are normalised, so cosine = dot product). Fast for tens of thousands of chunks
/// and needs no SQLite extension. Reloaded after indexing changes.
/// </summary>
public sealed class VectorIndex(Database db)
{
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private volatile Entry[]? _entries;

    private readonly record struct Entry(long ChunkId, float[] Vector);

    public int Count => _entries?.Length ?? 0;
    public bool Loaded => _entries is not null;

    public void Invalidate() => _entries = null;

    public async Task<List<(long ChunkId, float Score)>> SearchAsync(float[] query, int k, CancellationToken ct)
    {
        var entries = _entries ?? await LoadAsync(ct);
        if (entries.Length == 0) return [];

        var top = new PriorityQueue<long, float>(k + 1); // min-heap on score
        foreach (var e in entries)
        {
            if (e.Vector.Length != query.Length) continue; // embeddings from a different model
            var score = Dot(query, e.Vector);
            if (top.Count < k) top.Enqueue(e.ChunkId, score);
            else if (top.TryPeek(out _, out var lowest) && score > lowest) top.EnqueueDequeue(e.ChunkId, score);
        }

        var result = new List<(long, float)>(top.Count);
        while (top.TryDequeue(out var id, out var score)) result.Add((id, score));
        result.Reverse();
        return result;
    }

    private async Task<Entry[]> LoadAsync(CancellationToken ct)
    {
        await _loadLock.WaitAsync(ct);
        try
        {
            if (_entries is { } existing) return existing;
            var loaded = await Task.Run(() => db.LoadAllVectors().Select(v => new Entry(v.ChunkId, v.Vector)).ToArray(), ct);
            _entries = loaded;
            return loaded;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private static float Dot(float[] a, float[] b)
    {
        var sum = Vector<float>.Zero;
        var i = 0;
        var width = Vector<float>.Count;
        for (; i <= a.Length - width; i += width)
            sum += new Vector<float>(a, i) * new Vector<float>(b, i);
        var result = Vector.Dot(sum, Vector<float>.One);
        for (; i < a.Length; i++) result += a[i] * b[i];
        return result;
    }
}
