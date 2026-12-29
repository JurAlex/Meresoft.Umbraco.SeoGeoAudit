using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Finds sitemap URLs that answer with a class of HTTP errors.</summary>
internal static class SitemapStatus
{
    internal static async Task<CheckResult> CheckAsync(AuditContext ctx, int from, string template, CancellationToken ct)
    {
        var reported = false;
        var result = await Violations.CollectAsync(async found =>
        {
            await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, ct))
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, url);
                using var response = await ctx.Http.SendAsync(request, ct);
                var status = (int)response.StatusCode;
                if (status < from || status > from + 99) continue;
                if (Uri.TryCreate(url, UriKind.Absolute, out var address) && await RunScope.ReportsFailureAsync(ctx, address, ct))
                {
                    reported = true;
                    continue;
                }
                found.Add(url, $"HTTP {status}", template, url, status);
                if (found.Full) return;
            }
        }, stopsAtLimit: true);
        return reported && result.Status == AuditStatus.Passed
            ? CheckResult.NotApplicable("The failing URLs are audited pages that report their own status") : result;
    }
}
