using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Ingestion;
using uCollectAssist.Core.Llama;
using uCollectAssist.Core.Llm;
using uCollectAssist.Core.Rag;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

public sealed class DashboardController(
    Database db,
    LlamaServerHost llama,
    ZaiChatClient zai,
    IngestionStatus ingestion,
    VectorIndex index) : AdminControllerBase
{
    public IActionResult Index()
    {
        var (sources, documents, chunks) = db.GetCounts();
        var (total, unanswered, positive, negative) = db.GetQueryStats(DateTime.UtcNow.AddDays(-7));
        return View(new DashboardViewModel
        {
            Sources = sources,
            Documents = documents,
            Chunks = chunks,
            Queries7d = total,
            Unanswered7d = unanswered,
            Positive7d = positive,
            Negative7d = negative,
            ZaiConfigured = zai.IsConfigured,
            ZaiModel = zai.Model,
            LlamaState = llama.State,
            LlamaError = llama.Error,
            LlamaExecutable = llama.ExecutablePath,
            LlamaModel = llama.ModelPath,
            DatabasePath = db.FilePath,
            Ingestion = ingestion.Get(30),
        });
    }

    /// <summary>Polled by the admin pages for live indexing progress.</summary>
    [HttpGet]
    public IActionResult Status() => Json(new
    {
        ingestion = ingestion.Get(150),
        llama = new { state = llama.State.ToString(), error = llama.Error, restarts = llama.Restarts },
        indexedChunks = index.Loaded ? index.Count : (int?)null,
    });

    [HttpGet]
    public IActionResult LlamaLog() => Json(llama.RecentOutput.TakeLast(60));

    [HttpPost]
    public async Task<IActionResult> TestZai(CancellationToken ct)
    {
        var (ok, message) = await zai.TestAsync(ct);
        return Json(new { ok, message });
    }
}
