namespace uCollectAssist.Core.Ingestion;

public static class UrlTools
{
    /// <summary>Drops the fragment and a trailing slash so the same page is not indexed twice.</summary>
    public static Uri Normalize(Uri uri)
    {
        var b = new UriBuilder(uri) { Fragment = "" };
        if (b.Path.Length > 1 && b.Path.EndsWith('/')) b.Path = b.Path.TrimEnd('/');
        if ((b.Scheme == "https" && b.Port == 443) || (b.Scheme == "http" && b.Port == 80)) b.Port = -1;
        b.Host = b.Host.ToLowerInvariant();
        return b.Uri;
    }

    public static string Normalize(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) ? Normalize(u).ToString() : url.Trim();

    /// <summary>The prefix pages must start with: the configured one, or scheme + host of the source URL.</summary>
    public static string EffectivePrefix(string sourceUrl, string includePrefix)
    {
        if (!string.IsNullOrWhiteSpace(includePrefix)) return includePrefix.Trim();
        var u = new Uri(sourceUrl);
        return $"{u.Scheme}://{u.Host}/";
    }

    public static bool IsInScope(Uri uri, string prefix, IReadOnlyList<string> excludes)
    {
        var url = uri.ToString();
        // Ignore the scheme: http and https versions of the same prefix are both in scope.
        var withoutScheme = StripScheme(url);
        var prefixWithoutScheme = StripScheme(prefix);
        if (!withoutScheme.StartsWith(prefixWithoutScheme, StringComparison.OrdinalIgnoreCase) &&
            !(withoutScheme + "/").Equals(prefixWithoutScheme, StringComparison.OrdinalIgnoreCase))
            return false;
        return !excludes.Any(e => url.Contains(e, StringComparison.OrdinalIgnoreCase));
    }

    public static List<string> ParseList(string value) =>
        value.Split([',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string StripScheme(string url)
    {
        var i = url.IndexOf("://", StringComparison.Ordinal);
        return i >= 0 ? url[(i + 3)..] : url;
    }

    /// <summary>Skips links to files that are not web pages.</summary>
    public static bool LooksLikePage(Uri uri)
    {
        var ext = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
        return ext is "" or ".html" or ".htm" or ".aspx" or ".php" or ".asp";
    }
}
