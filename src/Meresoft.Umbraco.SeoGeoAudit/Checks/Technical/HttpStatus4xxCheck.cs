using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects HTTP 4xx responses for sitemap URLs.</summary>
public sealed class HttpStatus4xxCheck : AuditCheckBase
{
    public override string Id => "tech.http.status-4xx";
    public override string Title => "HTTP 4xx responses";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects HTTP 4xx responses for sitemap URLs";
    public override string Recommendation => "Correct inaccessible URLs in the sitemap";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, ct))
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await ctx.Http.SendAsync(request, ct);
            var status = (int)response.StatusCode;
            if (status is < 400 or > 499) continue;
            found.Add(url, $"HTTP {status}", "sitemap URL {0} returned HTTP {1}", url, status);
            if (found.Full) return;
        }
    }, stopsAtLimit: true);
}
