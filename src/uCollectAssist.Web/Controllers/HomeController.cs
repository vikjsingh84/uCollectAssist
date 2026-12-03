using Microsoft.AspNetCore.Mvc;
using uCollectAssist.Core.Data;
using uCollectAssist.Web.Models;

namespace uCollectAssist.Web.Controllers;

public sealed class HomeController(Database db) : Controller
{
    public IActionResult Index()
    {
        var settings = db.GetSetting<RagSettings>(SettingKeys.Rag);
        var sources = db.GetSources().Where(s => s.Enabled).ToList();
        return View(new HomeViewModel
        {
            Title = settings.WelcomeTitle,
            Subtitle = settings.WelcomeSubtitle,
            Suggestions = settings.SuggestedQuestions
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(8).ToList(),
            Sources = sources.Select(s => (s.Name, s.Url, s.DocumentCount)).ToList(),
        });
    }

    [Route("/error")]
    public IActionResult Error() => View();
}
