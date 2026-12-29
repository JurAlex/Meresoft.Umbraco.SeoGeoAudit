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

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) =>
        SitemapStatus.CheckAsync(ctx, 400, "sitemap URL {0} returned HTTP {1}", ct);
}
