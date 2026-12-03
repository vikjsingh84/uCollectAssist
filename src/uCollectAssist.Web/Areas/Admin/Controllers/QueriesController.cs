using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

public sealed class QueriesController(Database db) : AdminControllerBase
{
    private const int PageSize = 50;

    public IActionResult Index(string filter = "all", string? q = null, int page = 1)
    {
        page = Math.Max(1, page);
        var (items, total) = db.GetQueryLog(filter, q, page, PageSize);
        return View(new QueriesViewModel
        {
            Queries = new PagedList<QueryLogEntry> { Items = items, Total = total, Page = page, PageSize = PageSize },
            Filter = filter,
            Search = q,
        });
    }

    [HttpPost]
    public IActionResult Clear()
    {
        db.ClearQueryLog();
        Flash("The question log was cleared.");
        return RedirectToAction(nameof(Index));
    }
}
