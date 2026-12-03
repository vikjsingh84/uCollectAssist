using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Llm;
using uCollectAssist.Core.Rag;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Controllers;

/// <summary>Public JSON API used by the front-end chat.</summary>
[ApiController]
[Route("api")]
[IgnoreAntiforgeryToken]
public sealed class AskController(RagService rag, Database db, ILogger<AskController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Streams the answer as Server-Sent Events: sources, token*, (error), done.</summary>
    [HttpPost("ask")]
    public async Task Ask([FromBody] AskRequest request, CancellationToken ct)
    {
        var question = request.Question?.Trim() ?? "";
        Response.Headers.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";

        if (question.Length is 0 or > 2000)
        {
            await SendAsync("error", new { message = "Please enter a question (up to 2000 characters)." }, ct);
            await SendAsync("done", new { id = 0, answered = false }, ct);
            return;
        }

        var history = (request.History ?? [])
            .Where(h => h.Role is "user" or "assistant")
            .Select(h => new ChatMessage(h.Role, h.Content ?? ""))
            .ToList();

        try
        {
            await foreach (var evt in rag.AskAsync(question, history, ct))
            {
                switch (evt)
                {
                    case AnswerEvent.Sources s:
                        await SendAsync("sources", s.Items, ct);
                        break;
                    case AnswerEvent.Token t:
                        await SendAsync("token", new { text = t.Text }, ct);
                        break;
                    case AnswerEvent.Error e:
                        await SendAsync("error", new { message = e.Message }, ct);
                        break;
                    case AnswerEvent.Done d:
                        await SendAsync("done", new { id = d.QueryId, answered = d.Answered }, ct);
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // the browser closed the connection
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Answering failed");
            await SendAsync("error", new { message = "Sorry, something went wrong. Please try again." }, CancellationToken.None);
            await SendAsync("done", new { id = 0, answered = false }, CancellationToken.None);
        }
    }

    [HttpPost("feedback")]
    public IActionResult Feedback([FromBody] FeedbackRequest request)
    {
        if (request.Id <= 0) return BadRequest();
        db.SetFeedback(request.Id, request.Value);
        return NoContent();
    }

    private async Task SendAsync(string evt, object data, CancellationToken ct)
    {
        await Response.WriteAsync($"event: {evt}\ndata: {JsonSerializer.Serialize(data, Json)}\n\n", ct);
        await Response.Body.FlushAsync(ct);
    }
}
