using Meresoft.Umbraco.SeoGeoAudit.Engine;
using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Extracts page metadata, headings, links and image attributes.</summary>
public static class OnPageHelpers
{
    internal static async Task<IHtmlDocument> LoadAsync(AuditContext ctx, CancellationToken ct) =>
        TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));

    /// <summary>Returns the trimmed title or an empty string.</summary>
    public static string GetTitle(IHtmlDocument document) =>
        document.QuerySelector("title")?.TextContent.Trim() ?? string.Empty;

    /// <summary>Returns the trimmed meta description or an empty string.</summary>
    public static string GetMetaDescription(IHtmlDocument document) =>
        document.QuerySelector("meta[name='description' i]")?.GetAttribute("content")?.Trim() ?? string.Empty;

    /// <summary>Returns all H1 texts, including empty headings.</summary>
    public static IReadOnlyList<string> GetH1s(IHtmlDocument document) =>
        document.QuerySelectorAll("h1").Select(h => h.TextContent.Trim()).ToList();

    /// <summary>Returns heading levels and text in document order.</summary>
    public static IReadOnlyList<(int level, string text)> GetHeadings(IHtmlDocument document) =>
        document.QuerySelectorAll("h1,h2,h3,h4,h5,h6")
            .Select(h => (h.LocalName[1] - '0', h.TextContent.Trim())).ToList();

    /// <summary>Returns same-host links with their original href, relationship and text.</summary>
    public static IReadOnlyList<(string href, string rel, string text)> GetInternalLinks(
        IHtmlDocument document, string baseUrl)
    {
        var page = new Uri(baseUrl);
        var links = new List<(string, string, string)>();
        foreach (var link in document.QuerySelectorAll("a[href]"))
        {
            var href = link.GetAttribute("href")!;
            if (Uri.TryCreate(page, href, out var target) && target.Host == page.Host)
                links.Add((href, link.GetAttribute("rel") ?? string.Empty, link.TextContent.Trim()));
        }
        return links;
    }

    /// <summary>Preserves the distinction between absent and empty alternative text.</summary>
    public static IReadOnlyList<(string src, string? alt, bool isDecorative)> GetImages(IHtmlDocument document) =>
        document.QuerySelectorAll("img").Select(image =>
        {
            var alt = image.GetAttribute("alt");
            var decorative = string.Equals(image.GetAttribute("role"), "presentation", StringComparison.OrdinalIgnoreCase)
                || (alt == "" && image.Closest("header,footer") is not null);
            return (image.GetAttribute("src") ?? string.Empty, alt, decorative);
        }).ToList();

    internal static async Task<string?> FindDuplicateAsync(AuditContext ctx, IHtmlDocument current,
        Func<IHtmlDocument, string> extract, CancellationToken ct)
    {
        var value = extract(current);
        if (value.Length == 0)
            return null;

        var index = await DuplicateContentIndex.GetAsync(ctx, ct);
        return index.Duplicate(new Uri(ctx.Url), value, extract == GetTitle);
    }
}
