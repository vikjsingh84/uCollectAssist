using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using uCollectAssist.Core;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Llama;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

public sealed class SettingsController(
    Database db,
    IOptionsMonitor<ZaiOptions> zai,
    IOptions<LlamaOptions> llama,
    LlamaServerHost llamaHost) : AdminControllerBase
{
    public IActionResult Index() => View(Build(db.GetSetting<RagSettings>(SettingKeys.Rag)));

    [HttpPost]
    public IActionResult Index([Bind(Prefix = "Rag")] RagSettings rag)
    {
        if (rag.TopK is < 1 or > 30) ModelState.AddModelError("Rag.TopK", "Top K must be between 1 and 30.");
        if (rag.MinScore is < 0 or > 1) ModelState.AddModelError("Rag.MinScore", "Minimum score must be between 0 and 1.");
        if (rag.ChunkSize is < 100 or > 1500) ModelState.AddModelError("Rag.ChunkSize", "Chunk size must be between 100 and 1500 tokens.");
        if (rag.ChunkOverlap < 0 || rag.ChunkOverlap >= rag.ChunkSize / 2) ModelState.AddModelError("Rag.ChunkOverlap", "Overlap must be less than half the chunk size.");
        if (rag.Temperature is < 0 or > 1.5f) ModelState.AddModelError("Rag.Temperature", "Temperature must be between 0 and 1.5.");
        if (rag.MaxTokens is < 64 or > 8192) ModelState.AddModelError("Rag.MaxTokens", "Max tokens must be between 64 and 8192.");
        if (rag.HistoryTurns is < 0 or > 10) ModelState.AddModelError("Rag.HistoryTurns", "History turns must be between 0 and 10.");
        if (string.IsNullOrWhiteSpace(rag.SystemPrompt)) ModelState.AddModelError("Rag.SystemPrompt", "The system prompt is required.");
        if (string.IsNullOrWhiteSpace(rag.NotFoundMessage)) ModelState.AddModelError("Rag.NotFoundMessage", "The not-found message is required.");
        if (!ModelState.IsValid) return View(Build(rag));

        var old = db.GetSetting<RagSettings>(SettingKeys.Rag);
        rag.SuggestedQuestions ??= "";
        db.SaveSetting(SettingKeys.Rag, rag);

        Flash(old.ChunkSize != rag.ChunkSize || old.ChunkOverlap != rag.ChunkOverlap
            ? "Settings saved. Chunk settings changed: run indexing again so pages are re-chunked."
            : "Settings saved.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult ResetPrompt()
    {
        var rag = db.GetSetting<RagSettings>(SettingKeys.Rag);
        rag.SystemPrompt = RagSettings.DefaultSystemPrompt;
        rag.NotFoundMessage = RagSettings.DefaultNotFoundMessage;
        db.SaveSetting(SettingKeys.Rag, rag);
        Flash("System prompt and not-found message reset to the defaults.");
        return RedirectToAction(nameof(Index));
    }

    private SettingsViewModel Build(RagSettings rag) => new()
    {
        Rag = rag,
        ZaiBaseUrl = zai.CurrentValue.BaseUrl,
        ZaiModel = zai.CurrentValue.Model,
        ZaiConfigured = !string.IsNullOrWhiteSpace(zai.CurrentValue.ApiKey),
        LlamaUrl = llama.Value.BaseUrl,
        LlamaModel = llamaHost.ModelPath,
    };
}
