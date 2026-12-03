using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Ingestion;
using uCollectAssist.Core.Rag;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

public sealed class SourcesController(Database db, IngestionService ingestion, IngestionStatus status, VectorIndex index)
    : AdminControllerBase
{
    public IActionResult Index()
    {
        ViewBag.Status = status.Get(0);
        return View(db.GetSources());
    }

    public IActionResult Create() => View("Edit", new SourceFormModel());

    public IActionResult Edit(long id) =>
        db.GetSource(id) is { } s ? View(SourceFormModel.From(s)) : NotFound();

    [HttpPost]
    public IActionResult Save(SourceFormModel model)
    {
        ValidatePrefix(model);
        if (!ModelState.IsValid) return View("Edit", model);

        var source = model.ToSource();
        if (source.Id == 0)
        {
            source.Id = db.AddSource(source);
            Flash($"Source \"{source.Name}\" added.");
        }
        else
        {
            if (db.GetSource(source.Id) is null) return NotFound();
            db.UpdateSource(source);
            index.Invalidate(); // enabling/disabling changes what is searchable
            Flash($"Source \"{source.Name}\" saved.");
        }

        if (model.IndexNow && source.Enabled) ingestion.Enqueue(new IngestionJob(source.Id, false));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Run(long id, bool force)
    {
        if (db.GetSource(id) is null) return NotFound();
        ingestion.Enqueue(new IngestionJob(id, force));
        Flash(force ? "Full rebuild queued." : "Indexing queued.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult IndexAll(bool force)
    {
        ingestion.Enqueue(new IngestionJob(null, force));
        Flash(force ? "Full rebuild of all sources queued." : "Indexing of all sources queued.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Cancel()
    {
        status.CancelCurrent();
        Flash("Cancelling the running job…");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Delete(long id)
    {
        if (db.GetSource(id) is not { } s) return NotFound();
        if (status.Running) status.CancelCurrent();
        db.DeleteSource(id);
        index.Invalidate();
        Flash($"Source \"{s.Name}\" and its indexed pages were deleted.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Clear(long id)
    {
        if (db.GetSource(id) is not { } s) return NotFound();
        db.DeleteAllDocuments(id);
        index.Invalidate();
        Flash($"Indexed pages of \"{s.Name}\" were removed. The source itself was kept.");
        return RedirectToAction(nameof(Index));
    }

    private void ValidatePrefix(SourceFormModel model)
    {
        if (!Uri.TryCreate(model.Url, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https"))
            ModelState.AddModelError(nameof(model.Url), "Enter a full http(s) URL.");
        if (!string.IsNullOrWhiteSpace(model.IncludePrefix) &&
            !Uri.TryCreate(model.IncludePrefix, UriKind.Absolute, out _))
            ModelState.AddModelError(nameof(model.IncludePrefix), "The include prefix must be a full URL, e.g. https://example.com/docs/");
    }
}
