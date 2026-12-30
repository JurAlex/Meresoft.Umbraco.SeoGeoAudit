using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Tells what a run reports, so that two checks do not report the same cause.</summary>
internal sealed class RunScope(Func<string, bool> selected, Func<string?, DocumentProfile> profile,
    Func<Action<IPublishedContent?, string>, CancellationToken, Task> visitPages) : IDisposable
{
    internal const string PageStatus = "tech.http.page-status";
    internal const string CanonicalConflict = "tech.canonical.conflict";
    internal const string CanonicalTarget = "tech.canonical.target";

    private readonly BoundedCache<Dictionary<string, Uri>> pages = new(1);

    private bool Reports(string checkId, IPublishedContent? page) =>
        selected(checkId) && !profile(page?.ContentType.Alias).Exclude.Contains(checkId);

    /// <summary>Whether another check of this run evaluates the page of this context.</summary>
    internal static bool Reports(AuditContext ctx, string checkId) =>
        ctx.Http is AuditClient { Cache.Scope: { } scope } && scope.Reports(checkId, ctx.Page);

    /// <summary>Whether the failure of an address is already a finding of an audited page. Call it for failed addresses only.</summary>
    internal static async Task<bool> ReportsFailureAsync(AuditContext ctx, Uri address, CancellationToken ct) =>
        ctx.Http is AuditClient { Cache.Scope: { } scope } && await scope.ReportsFailureAsync(ctx.Http, address, ct);

    private async Task<bool> ReportsFailureAsync(HttpClient http, Uri address, CancellationToken ct)
    {
        if (!selected(PageStatus)) return false;
        // Broken addresses are rare, so the tree is read again only when the first one is met.
        var known = await pages.GetAsync(PageStatus, async () =>
        {
            var found = new Dictionary<string, Uri>(StringComparer.Ordinal);
            await visitPages((page, url) =>
            {
                if (Reports(PageStatus, page)) found.TryAdd(Key(new Uri(url)), new Uri(url));
            }, ct);
            return found;
        }, _ => 1, ct);
        if (!known.TryGetValue(Key(address), out var owner)) return false;
        if (WithoutFragment(owner) == WithoutFragment(address)) return true;
        // The addresses differ in a trailing slash. The page may open even if this address does not.
        try
        {
            using var response = await http.GetAsync(owner, ct);
            return (int)response.StatusCode >= 400;
        }
        catch (HttpRequestException)
        {
            return true;
        }
    }

    internal static string WithoutFragment(Uri uri) => uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped);

    private static string Key(Uri uri) => $"{uri.GetLeftPart(UriPartial.Path).TrimEnd('/')}{uri.Query}";

    public void Dispose() => pages.Dispose();
}
