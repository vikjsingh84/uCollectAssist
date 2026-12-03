using uCollectAssist.Core.Data;

namespace uCollectAssist.Web.Infrastructure;

public static class SeedData
{
    /// <summary>On first run, adds the uCollect Help Scout knowledge base as the default source.</summary>
    public static void Run(Database db)
    {
        if (db.GetSources().Count > 0) return;

        db.AddSource(new Source
        {
            Name = "uCollect Knowledge Base",
            Url = "https://ucollect.helpscoutdocs.com/",
            Mode = CrawlMode.Sitemap,
            IncludePrefix = "https://ucollect.helpscoutdocs.com/article/",
            ExcludePatterns = "",
            ContentSelector = "#fullArticle",
            MaxDepth = 3,
            MaxPages = 1000,
            Enabled = true,
        });
    }
}
