using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Detects root disallow rules for known AI crawlers.</summary>
public sealed class AiCrawlersAllowedCheck : AuditCheckBase
{
    public override string Id => "geo.ai-crawlers.allowed";
    public override string Title => "AI crawler access";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Detects root disallow rules for known AI crawlers";
    public override string Recommendation => "Review crawler-specific and global robots.txt rules";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var bot = GeoHelpers.BlockedCrawler(await TechnicalHelpers.RobotsLinesAsync(ctx, ct));
        return bot is null ? CheckResult.Pass() : CheckResult.Fail("AI crawler '{0}' blocked by robots.txt", bot);
    }
}
