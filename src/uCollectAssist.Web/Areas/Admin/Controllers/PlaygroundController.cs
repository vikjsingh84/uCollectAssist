using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Rag;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

/// <summary>Lets an admin see what retrieval returns for a question, and the exact prompt sent to the model.</summary>
public sealed class PlaygroundController(Database db, RagService rag) : AdminControllerBase
{
    public IActionResult Index() => View();

    [HttpPost]
    public async Task<IActionResult> Retrieve([FromBody] PlaygroundRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Question)) return BadRequest(new { error = "Enter a question." });
        var settings = db.GetSetting<RagSettings>(SettingKeys.Rag);
        try
        {
            var started = DateTime.UtcNow;
            var result = await rag.RetrieveAsync(request.Question.Trim(), settings, ct);
            var messages = RagService.BuildMessages(settings, result.Context, request.Question.Trim(), []);
            return Json(new
            {
                ms = (int)(DateTime.UtcNow - started).TotalMilliseconds,
                topScore = result.TopScore,
                minScore = settings.MinScore,
                hits = result.Hits.Select(h => new { h.Title, h.Url, h.Heading, h.Text, h.Score }),
                prompt = messages.Select(m => new { m.Role, m.Content }),
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Json(new { error = ex.Message });
        }
    }
}
