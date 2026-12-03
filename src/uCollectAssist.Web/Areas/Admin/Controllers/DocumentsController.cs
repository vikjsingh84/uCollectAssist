using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Rag;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

public sealed class DocumentsController(Database db, VectorIndex index) : AdminControllerBase
{
    private const int PageSize = 50;

    public IActionResult Index(long? sourceId, string? q, int page = 1)
    {
        page = Math.Max(1, page);
        var (items, total) = db.SearchDocuments(sourceId, q, page, PageSize);
        return View(new DocumentsViewModel
        {
            Documents = new PagedList<Document> { Items = items, Total = total, Page = page, PageSize = PageSize },
            Sources = db.GetSources(),
            SourceId = sourceId,
            Search = q,
        });
    }

    public IActionResult Details(long id)
    {
        if (db.GetDocument(id) is not { } doc) return NotFound();
        ViewBag.Chunks = db.GetChunks(id);
        return View(doc);
    }

    [HttpPost]
    public IActionResult Delete(long id)
    {
        if (db.GetDocument(id) is not { } doc) return NotFound();
        db.DeleteDocument(id);
        index.Invalidate();
        Flash($"\"{doc.Title}\" was removed from the index. It will come back on the next crawl unless the source excludes it.");
        return RedirectToAction(nameof(Index), new { sourceId = doc.SourceId });
    }
}
