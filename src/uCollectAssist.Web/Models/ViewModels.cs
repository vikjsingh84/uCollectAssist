using System.ComponentModel.DataAnnotations;
using uCollectAssist.Core.Data;
using uCollectAssist.Core.Ingestion;
using uCollectAssist.Core.Llama;

namespace uCollectAssist.Web.Models;

public sealed class HomeViewModel
{
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public List<string> Suggestions { get; set; } = [];
    public List<(string Name, string Url, int Documents)> Sources { get; set; } = [];
}

public sealed class AskRequest
{
    public string Question { get; set; } = "";
    public List<HistoryItem> History { get; set; } = [];
}

public sealed class HistoryItem
{
    public string Role { get; set; } = "";
    public string Content { get; set; } = "";
}

public sealed class FeedbackRequest
{
    public long Id { get; set; }
    public int Value { get; set; }
}

public sealed class LoginViewModel
{
    [Required] public string Username { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    public string? ReturnUrl { get; set; }
}

public sealed class SetupViewModel
{
    [Required, StringLength(50, MinimumLength = 3)] public string Username { get; set; } = "";
    [Required, DataType(DataType.Password), MinLength(8)] public string Password { get; set; } = "";
    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class DashboardViewModel
{
    public int Sources { get; set; }
    public int Documents { get; set; }
    public int Chunks { get; set; }
    public int Queries7d { get; set; }
    public int Unanswered7d { get; set; }
    public int Positive7d { get; set; }
    public int Negative7d { get; set; }
    public bool ZaiConfigured { get; set; }
    public string ZaiModel { get; set; } = "";
    public LlamaState LlamaState { get; set; }
    public string? LlamaError { get; set; }
    public string LlamaExecutable { get; set; } = "";
    public string LlamaModel { get; set; } = "";
    public string DatabasePath { get; set; } = "";
    public IngestionStatus.Snapshot Ingestion { get; set; } = null!;
}

public sealed class SourceFormModel
{
    public long Id { get; set; }

    [Required, StringLength(100)] public string Name { get; set; } = "";

    [Required, Url, Display(Name = "URL")] public string Url { get; set; } = "";

    public CrawlMode Mode { get; set; } = CrawlMode.Sitemap;

    [Display(Name = "Include prefix")] public string? IncludePrefix { get; set; }

    [Display(Name = "Exclude patterns")] public string? ExcludePatterns { get; set; }

    [Display(Name = "Content selector")] public string? ContentSelector { get; set; }

    [Range(0, 10), Display(Name = "Max depth")] public int MaxDepth { get; set; } = 3;

    [Range(1, 10000), Display(Name = "Max pages")] public int MaxPages { get; set; } = 500;

    public bool Enabled { get; set; } = true;

    [Display(Name = "Index now")] public bool IndexNow { get; set; } = true;

    public static SourceFormModel From(Source s) => new()
    {
        Id = s.Id, Name = s.Name, Url = s.Url, Mode = s.Mode, IncludePrefix = s.IncludePrefix,
        ExcludePatterns = s.ExcludePatterns, ContentSelector = s.ContentSelector, MaxDepth = s.MaxDepth,
        MaxPages = s.MaxPages, Enabled = s.Enabled, IndexNow = false,
    };

    public Source ToSource() => new()
    {
        Id = Id, Name = Name.Trim(), Url = Url.Trim(), Mode = Mode, IncludePrefix = IncludePrefix?.Trim() ?? "",
        ExcludePatterns = ExcludePatterns?.Trim() ?? "", ContentSelector = ContentSelector?.Trim() ?? "",
        MaxDepth = MaxDepth, MaxPages = MaxPages, Enabled = Enabled,
    };
}

public sealed class PagedList<T>
{
    public List<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int Total { get; init; }
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
}

public sealed class DocumentsViewModel
{
    public PagedList<Document> Documents { get; set; } = new();
    public List<Source> Sources { get; set; } = [];
    public long? SourceId { get; set; }
    public string? Search { get; set; }
}

public sealed class QueriesViewModel
{
    public PagedList<QueryLogEntry> Queries { get; set; } = new();
    public string Filter { get; set; } = "all";
    public string? Search { get; set; }
}

public sealed class SettingsViewModel
{
    public RagSettings Rag { get; set; } = new();
    public string ZaiBaseUrl { get; set; } = "";
    public string ZaiModel { get; set; } = "";
    public bool ZaiConfigured { get; set; }
    public string LlamaUrl { get; set; } = "";
    public string LlamaModel { get; set; } = "";
}

public sealed class UsersViewModel
{
    public List<AdminUser> Users { get; set; } = [];
    public string CurrentUser { get; set; } = "";
}

public sealed class PlaygroundRequest
{
    public string Question { get; set; } = "";
}
