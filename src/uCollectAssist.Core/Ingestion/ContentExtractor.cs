using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace uCollectAssist.Core.Ingestion;

public sealed record Section(string Heading, List<string> Paragraphs);

public sealed record ExtractedPage(string Title, List<Section> Sections, List<Uri> Links)
{
    public string PlainText => string.Join("\n", Sections.SelectMany(s => s.Paragraphs.Prepend(s.Heading)).Where(t => t.Length > 0));
}

/// <summary>Turns an HTML page into a title, heading-based sections of paragraphs, and the links it contains.</summary>
public static partial class ContentExtractor
{
    /// <summary>Tried in order when a source has no ContentSelector. #fullArticle is Help Scout Docs.</summary>
    private static readonly string[] AutoSelectors = ["#fullArticle", "article", "main", "[role=main]", "#content", ".content", "body"];

    private const string NoiseSelector =
        "script, style, noscript, template, svg, iframe, form, nav, header, footer, aside, button, " +
        ".printArticle, .articleRatings, .articleFoot, #sidebar, .sidebar, .breadcrumb, .breadcrumbs, " +
        "[role=navigation], [aria-hidden=true], .sr-only";

    private const string BlockSelector = "h1, h2, h3, h4, h5, h6, p, li, pre, blockquote, tr, dt, dd, figcaption";

    public static ExtractedPage Extract(string html, Uri pageUrl, string? contentSelector)
    {
        var doc = new HtmlParser().ParseDocument(html);
        var links = ExtractLinks(doc, pageUrl);

        var root = FindRoot(doc, contentSelector);
        foreach (var el in root.QuerySelectorAll(NoiseSelector).ToList()) el.Remove();

        var title = Clean(root.QuerySelector("h1")?.TextContent ?? "");
        if (title.Length == 0) title = CleanTitle(doc.Title ?? pageUrl.AbsolutePath);

        var sections = new List<Section>();
        var current = new Section("", []);
        sections.Add(current);

        foreach (var el in root.QuerySelectorAll(BlockSelector))
        {
            if (HasBlockAncestor(el, root)) continue;

            if (el.LocalName is ['h', >= '1' and <= '6'])
            {
                var heading = Clean(el.TextContent);
                if (heading.Length == 0 || heading.Equals(title, StringComparison.OrdinalIgnoreCase)) continue;
                current = new Section(heading, []);
                sections.Add(current);
                continue;
            }

            var text = el.LocalName switch
            {
                "li" => "- " + Clean(OwnText(el)),
                "tr" => string.Join(" | ", el.Children.Select(c => Clean(c.TextContent)).Where(t => t.Length > 0)),
                "pre" => el.TextContent.Trim(),
                _ => Clean(el.TextContent),
            };
            if (text is "" or "- ") continue;
            current.Paragraphs.Add(text);
        }

        // Pages that keep text directly in <div>s: fall back to the root text split into lines.
        var structuredLength = sections.Sum(s => s.Paragraphs.Sum(p => p.Length));
        var rootText = root.TextContent;
        if (structuredLength < 0.3 * Clean(rootText).Length)
        {
            var lines = rootText.Split('\n').Select(Clean).Where(l => l.Length > 0).ToList();
            sections = [new Section("", lines)];
        }

        sections.RemoveAll(s => s.Paragraphs.Count == 0);
        return new ExtractedPage(title, sections, links);
    }

    private static IElement FindRoot(AngleSharp.Html.Dom.IHtmlDocument doc, string? contentSelector)
    {
        if (!string.IsNullOrWhiteSpace(contentSelector))
        {
            try
            {
                if (doc.QuerySelector(contentSelector) is { } custom) return custom;
            }
            catch (Exception)
            {
                // invalid selector: fall back to automatic detection
            }
        }
        foreach (var sel in AutoSelectors)
            if (doc.QuerySelector(sel) is { } el && Clean(el.TextContent).Length > 100)
                return el;
        return doc.Body ?? doc.DocumentElement;
    }

    /// <summary>Nested blocks (a &lt;p&gt; inside an &lt;li&gt;) are covered by their ancestor, except nested lists.</summary>
    private static bool HasBlockAncestor(IElement el, IElement root)
    {
        for (var p = el.ParentElement; p is not null && p != root; p = p.ParentElement)
        {
            if (p.LocalName is "p" or "pre" or "blockquote" or "tr" or "dt" or "dd" or "figcaption") return true;
            if (p.LocalName == "li" && el.LocalName != "li") return true;
        }
        return false;
    }

    /// <summary>Text of a list item without its nested lists (those are emitted as their own items).</summary>
    private static string OwnText(IElement li)
    {
        var sb = new StringBuilder();
        foreach (var node in li.ChildNodes)
        {
            if (node is IElement { LocalName: "ul" or "ol" }) continue;
            sb.Append(node.TextContent).Append(' ');
        }
        return sb.ToString();
    }

    private static List<Uri> ExtractLinks(AngleSharp.Html.Dom.IHtmlDocument doc, Uri pageUrl)
    {
        var links = new List<Uri>();
        foreach (var a in doc.QuerySelectorAll("a[href]"))
        {
            var href = a.GetAttribute("href");
            if (string.IsNullOrWhiteSpace(href) || href.StartsWith('#') ||
                href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) continue;
            if (Uri.TryCreate(pageUrl, href, out var uri) && uri.Scheme is "http" or "https")
                links.Add(UrlTools.Normalize(uri));
        }
        return links;
    }

    public static string Clean(string s) => Whitespace().Replace(s, " ").Trim();

    private static string CleanTitle(string title)
    {
        // "Getting started in uCollect - uCollect" -> "Getting started in uCollect"
        var t = Clean(title);
        var dash = t.LastIndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? t[..dash] : t;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
