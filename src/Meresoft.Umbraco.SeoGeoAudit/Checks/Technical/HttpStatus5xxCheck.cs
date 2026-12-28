using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects HTTP 5xx responses for sitemap URLs.</summary>
public sealed class HttpStatus5xxCheck : AuditCheckBase
{
    public override string Id => "tech.http.status-5xx";
    public override string Title => "HTTP 5xx responses";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects HTTP 5xx responses for sitemap URLs";
    public override string Recommendation => "Resolve server errors for the affected URLs";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, ct))
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await ctx.Http.SendAsync(request, ct);
            var status = (int)response.StatusCode;
            if (status is >= 500 and <= 599)
                return CheckResult.Fail("sitemap URL {0} returned HTTP {1} (server error)", url, status);
        }
        return CheckResult.Pass();
    }
}
