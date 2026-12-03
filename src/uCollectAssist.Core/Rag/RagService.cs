using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Llama;
using uCollectAssist.Core.Llm;

namespace uCollectAssist.Core.Rag;

public sealed record SourceRef(int Number, string Title, string Url, string Heading, float Score);

/// <summary>One event of a streamed answer: the cited sources first, then text, then the end.</summary>
public abstract record AnswerEvent
{
    public sealed record Sources(IReadOnlyList<SourceRef> Items) : AnswerEvent;
    public sealed record Token(string Text) : AnswerEvent;
    public sealed record Done(long QueryId, bool Answered) : AnswerEvent;
    public sealed record Error(string Message) : AnswerEvent;
}

public sealed record Retrieval(IReadOnlyList<ChunkHit> Hits, float TopScore, string Context, IReadOnlyList<SourceRef> Sources);

public sealed class RagService(Database db, LlamaEmbedder embedder, VectorIndex index, ZaiChatClient chat)
{
    /// <summary>Embeds the question and returns the best chunks above the minimum score, max 3 per page.</summary>
    public async Task<Retrieval> RetrieveAsync(string question, RagSettings settings, CancellationToken ct)
    {
        var queryVector = await embedder.EmbedQueryAsync(question, ct);
        var candidates = await index.SearchAsync(queryVector, settings.TopK * 3, ct);
        var topScore = candidates.Count > 0 ? candidates[0].Score : 0f;

        var wanted = candidates.Where(c => c.Score >= settings.MinScore).ToList();
        var byId = db.GetChunkHits(wanted.Select(c => c.ChunkId).ToList()).ToDictionary(h => h.ChunkId);

        var hits = new List<ChunkHit>();
        var perDoc = new Dictionary<long, int>();
        foreach (var (chunkId, score) in wanted)
        {
            if (!byId.TryGetValue(chunkId, out var hit)) continue;
            perDoc[hit.DocumentId] = perDoc.GetValueOrDefault(hit.DocumentId) + 1;
            if (perDoc[hit.DocumentId] > 3) continue;
            hit.Score = score;
            hits.Add(hit);
            if (hits.Count >= settings.TopK) break;
        }

        // Number sources per page, so [1] always means the same article.
        var docNumbers = new Dictionary<long, int>();
        var sources = new List<SourceRef>();
        var context = new StringBuilder();
        foreach (var hit in hits)
        {
            if (!docNumbers.TryGetValue(hit.DocumentId, out var n))
            {
                n = docNumbers.Count + 1;
                docNumbers[hit.DocumentId] = n;
                sources.Add(new SourceRef(n, hit.Title, hit.Url, hit.Heading, hit.Score));
            }
            context.Append('[').Append(n).Append("] ").Append(hit.Title);
            if (hit.Heading.Length > 0) context.Append(" > ").Append(hit.Heading);
            context.Append('\n').Append(hit.Url).Append("\n\n").Append(hit.Text).Append("\n\n---\n\n");
        }

        return new Retrieval(hits, topScore, context.ToString(), sources);
    }

    /// <summary>Retrieves context, streams the model's answer, and logs the question.</summary>
    public async IAsyncEnumerable<AnswerEvent> AskAsync(
        string question, IReadOnlyList<ChatMessage> history, [EnumeratorCancellation] CancellationToken ct)
    {
        var settings = db.GetSetting<RagSettings>(SettingKeys.Rag);
        var sw = Stopwatch.StartNew();
        var log = new QueryLogEntry { Question = question };
        var answer = new StringBuilder();

        // Follow-up questions ("and for Xero?") are retrieved together with the previous question.
        var lastUserTurn = history.LastOrDefault(m => m.Role == "user")?.Content;
        var retrievalQuery = lastUserTurn is null ? question : $"{lastUserTurn}\n{question}";

        Retrieval? retrieval = null;
        string? error = null;
        try
        {
            retrieval = await RetrieveAsync(retrievalQuery, settings, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = $"Search is unavailable: {ex.Message}";
        }

        if (retrieval is null)
        {
            log.Error = error!;
            yield return new AnswerEvent.Error("Sorry, the assistant is not available right now. Please try again shortly.");
            yield return new AnswerEvent.Done(Save(log, sw), false);
            yield break;
        }

        log.TopScore = retrieval.TopScore;
        log.SourceUrls = string.Join("\n", retrieval.Sources.Select(s => s.Url));

        if (retrieval.Hits.Count == 0)
        {
            log.Answer = settings.NotFoundMessage;
            yield return new AnswerEvent.Sources([]);
            yield return new AnswerEvent.Token(settings.NotFoundMessage);
            yield return new AnswerEvent.Done(Save(log, sw), false);
            yield break;
        }

        yield return new AnswerEvent.Sources(retrieval.Sources);

        var messages = BuildMessages(settings, retrieval.Context, question, history);
        var stream = chat.StreamAsync(messages, settings.Temperature, settings.MaxTokens, ct).GetAsyncEnumerator(ct);
        try
        {
            while (true)
            {
                string token;
                try
                {
                    if (!await stream.MoveNextAsync()) break;
                    token = stream.Current;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    error = ex.Message;
                    break;
                }
                answer.Append(token);
                yield return new AnswerEvent.Token(token);
            }
        }
        finally
        {
            await stream.DisposeAsync();
        }

        log.Answer = answer.ToString();
        if (error is not null)
        {
            log.Error = error;
            yield return new AnswerEvent.Error(answer.Length == 0
                ? "Sorry, the assistant could not answer right now. Please try again shortly."
                : "The answer was interrupted. Please try again.");
        }

        log.Answered = error is null && answer.Length > 0 && !LooksLikeNotFound(log.Answer);
        yield return new AnswerEvent.Done(Save(log, sw), log.Answered);
    }

    public static List<ChatMessage> BuildMessages(RagSettings settings, string context, string question, IReadOnlyList<ChatMessage> history)
    {
        var messages = new List<ChatMessage>
        {
            new("system", settings.SystemPrompt.Trim() +
                          "\n\nIf the documentation does not answer the question, reply with exactly:\n" + settings.NotFoundMessage),
        };
        foreach (var m in history.TakeLast(settings.HistoryTurns * 2))
            if (m.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(m.Content))
                messages.Add(new ChatMessage(m.Role, Truncate(m.Content, 2000)));

        messages.Add(new("user", $"""
            Documentation excerpts:

            {context}
            Question: {question}
            """));
        return messages;
    }

    private bool LooksLikeNotFound(string answer) =>
        answer.Contains("couldn't find this in the uCollect documentation", StringComparison.OrdinalIgnoreCase) ||
        answer.Trim().Equals(db.GetSetting<RagSettings>(SettingKeys.Rag).NotFoundMessage.Trim(), StringComparison.OrdinalIgnoreCase);

    private long Save(QueryLogEntry log, Stopwatch sw)
    {
        log.DurationMs = (int)sw.ElapsedMilliseconds;
        try
        {
            return db.AddQueryLog(log);
        }
        catch
        {
            return 0; // logging must never break answering
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
