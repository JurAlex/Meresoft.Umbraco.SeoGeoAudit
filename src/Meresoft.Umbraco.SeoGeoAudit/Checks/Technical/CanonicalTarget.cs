using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>How a canonical URL answered. Status 0 means that it did not answer.</summary>
internal sealed record CanonicalTarget(int Status, Uri? Location, bool Noindex)
{
    /// <summary>Returns the canonical URL of a page when it has exactly one that leads to the same site.</summary>
    internal static Uri? Find(IHtmlDocument document, Uri page)
    {
        var links = document.QuerySelectorAll("link[rel~='canonical' i]");
        var href = links.FirstOrDefault()?.GetAttribute("href");
        return links.Length == 1 && !string.IsNullOrWhiteSpace(href) && Uri.TryCreate(page, href, out var target) &&
               target.Scheme is "http" or "https" && target.Authority == page.Authority ? target : null;
    }

    /// <summary>Reads a canonical URL without following redirects, once per run.</summary>
    internal static async Task<CheckResult> JudgeAsync(AuditContext ctx, Uri target, CancellationToken ct)
    {
        var client = ctx.Http as AuditClient;
        var url = RunScope.WithoutFragment(target);
        var answer = client == null ? await ReadAsync(ctx.Http, url, ct)
            : await client.Cache.Canonicals.GetAsync((url, ctx.Culture), async () =>
            {
                using var direct = client.Cache.Client(ctx.Culture, false);
                return await ReadAsync(direct, url, ct);
            }, _ => 256 + 2 * url.Length, ct);
        if (answer.Status is 0 or 429) return CheckResult.Skip($"Canonical URL {url} did not answer");
        if (answer.Status >= 400)
            return await RunScope.ReportsFailureAsync(ctx, target, ct)
                ? CheckResult.NotApplicable("The canonical URL is an audited page that reports its own status")
                : CheckResult.Fail("Canonical URL {0} on {1} returned HTTP {2}", url, ctx.Url, answer.Status);
        if (answer.Location != null)
            return CheckResult.Fail("Canonical URL {0} on {1} redirects to {2}", url, ctx.Url, answer.Location);
        return answer.Noindex ? CheckResult.Fail("Canonical URL {0} on {1} has noindex", url, ctx.Url) : CheckResult.Pass();
    }

    private static async Task<CanonicalTarget> ReadAsync(HttpClient http, string url, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            var status = (int)response.StatusCode;
            if (status is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location)
                return new(status, new Uri(new Uri(url), location), false);
            if (!response.IsSuccessStatusCode) return new(status, null, false);
            if (TechnicalHelpers.HasDirective(response, "noindex")) return new(status, null, true);
            using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
            return new(status, null, TechnicalHelpers.HasNoindex(document));
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Remembered as well, so that other pages do not wait for the same address again.
            return new(0, null, false);
        }
    }
}
