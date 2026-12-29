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

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) =>
        SitemapStatus.CheckAsync(ctx, 500, "sitemap URL {0} returned HTTP {1} (server error)", ct);
}
