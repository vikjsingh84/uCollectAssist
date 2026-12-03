using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace uCollectAssist.Core.Llm;

public sealed record ChatMessage(string Role, string Content);

/// <summary>Streaming chat completions against z.ai (GLM). The API is OpenAI-compatible.</summary>
public sealed class ZaiChatClient(HttpClient http, IOptionsMonitor<ZaiOptions> options)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.CurrentValue.ApiKey);

    public string Model => options.CurrentValue.Model;

    /// <summary>Streams the answer text as it is generated.</summary>
    public async IAsyncEnumerable<string> StreamAsync(
        IReadOnlyList<ChatMessage> messages, float temperature, int maxTokens,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var opt = options.CurrentValue;
        if (string.IsNullOrWhiteSpace(opt.ApiKey))
            throw new InvalidOperationException("The z.ai API key is not set. Add it to Zai:ApiKey in appsettings.json.");

        using var request = BuildRequest(opt, messages, temperature, maxTokens, stream: true);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(opt.TimeoutSeconds));

        using var resp = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException(await DescribeErrorAsync(resp, cts.Token));

        await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(cts.Token) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var payload = line[5..].Trim();
            if (payload == "[DONE]") yield break;

            var node = JsonNode.Parse(payload);
            if (node?["error"] is { } err)
                throw new HttpRequestException($"z.ai error: {err["message"] ?? err}");

            // Only "content" is shown; "reasoning_content" (thinking) is ignored.
            var text = node?["choices"]?[0]?["delta"]?["content"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(text)) yield return text;
        }
    }

    /// <summary>Sends a tiny request to check the key, model and connectivity.</summary>
    public async Task<(bool Ok, string Message)> TestAsync(CancellationToken ct)
    {
        try
        {
            var sb = new StringBuilder();
            await foreach (var t in StreamAsync([new("user", "Reply with the single word: OK")], 0f, 16, ct))
                sb.Append(t);
            return (true, $"Connected to {Model}. Reply: {sb.ToString().Trim()}");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return (false, ex.Message);
        }
    }

    private static HttpRequestMessage BuildRequest(ZaiOptions opt, IReadOnlyList<ChatMessage> messages, float temperature, int maxTokens, bool stream)
    {
        var body = new JsonObject
        {
            ["model"] = opt.Model,
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)new JsonObject { ["role"] = m.Role, ["content"] = m.Content }).ToArray()),
            ["temperature"] = temperature,
            ["max_tokens"] = maxTokens,
            ["stream"] = stream,
            ["thinking"] = new JsonObject { ["type"] = opt.EnableThinking ? "enabled" : "disabled" },
        };

        var url = opt.BaseUrl.TrimEnd('/') + "/chat/completions";
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opt.ApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        return request;
    }

    private static async Task<string> DescribeErrorAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        var body = await resp.Content.ReadAsStringAsync(ct);
        try
        {
            var msg = JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(msg)) body = msg;
        }
        catch (JsonException)
        {
            // not JSON
        }
        if (body.Length > 300) body = body[..300] + "…";
        return $"z.ai request failed ({(int)resp.StatusCode} {resp.ReasonPhrase}): {body}";
    }
}
