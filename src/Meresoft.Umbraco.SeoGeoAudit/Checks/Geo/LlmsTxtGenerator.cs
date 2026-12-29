using System.Text;
using System.Text.RegularExpressions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Builds a stable Markdown index from published page metadata without network requests.</summary>
public sealed class LlmsTxtGenerator
{
    /// <summary>Returns one entry for each distinct HTTP or HTTPS page URL.</summary>
    public Task<string> GenerateAsync(IEnumerable<AuditContext> pages, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entries = new SortedDictionary<string, (string Title, string Description)>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            ct.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(page.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                continue;

            var url = uri.GetLeftPart(UriPartial.Query);
            string? Property(string alias) => page.Page?.GetProperty(alias)?.GetValue(page.Culture)?.ToString();
            var title = Clean(Property("metaTitle"));
            if (title.Length == 0) title = Clean(page.Page?.Name);
            if (title.Length == 0) title = Clean(Uri.UnescapeDataString(uri.Segments.Last()).Trim('/').Replace('-', ' '));
            if (title.Length == 0) title = uri.Host;
            var description = Clean(Property("metaDescription"));
            if (description.Length == 0) description = Clean(Property("summary"));
            if (description.Length == 0) description = title;

            // Resolve duplicate URLs identically even if cultures arrive in a different order.
            if (!entries.TryGetValue(url, out var prior) || string.CompareOrdinal(title, prior.Title) < 0 ||
                (title == prior.Title && string.CompareOrdinal(description, prior.Description) < 0))
                entries[url] = (title, description);
        }

        var site = entries.Count == 0 ? "Site" : new Uri(entries.First().Key).Host;
        var markdown = new StringBuilder("# ").Append(site).Append("\n\n## Pages\n\n");
        foreach (var (url, entry) in entries)
        {
            ct.ThrowIfCancellationRequested();
            var destination = url.Replace("(", "%28").Replace(")", "%29");
            markdown.Append("- [").Append(entry.Title).Append("](").Append(destination)
                .Append("): ").Append(entry.Description).Append('\n');
        }
        return Task.FromResult(markdown.ToString());
    }

    private static string Clean(string? value) =>
        SafeRegex.Replace(value ?? "", @"\s+", " ").Trim().Replace("\\", "\\\\")
            .Replace("[", "\\[").Replace("]", "\\]").Replace("<", "&lt;").Replace(">", "&gt;");
}
