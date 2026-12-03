using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace uCollectAssist.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize]
public abstract class AdminControllerBase : Controller
{
    protected long CurrentUserId => long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    /// <summary>One-line message shown at the top of the next page.</summary>
    protected void Flash(string message, bool error = false)
    {
        TempData["Flash"] = message;
        TempData["FlashError"] = error;
    }
}
