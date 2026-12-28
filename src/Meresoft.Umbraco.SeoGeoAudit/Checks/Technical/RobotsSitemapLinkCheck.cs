using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that robots.txt advertises a sitemap URL.</summary>
public sealed class RobotsSitemapLinkCheck : AuditCheckBase
{
    public override string Id => "tech.robots.sitemap-link";
    public override string Title => "Sitemap directive in robots.txt";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that robots.txt advertises a sitemap URL";
    public override string Recommendation => "Add a Sitemap directive with an absolute HTTP or HTTPS URL";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var lines = await TechnicalHelpers.RobotsLinesAsync(ctx, ct);
        return lines.Any(line => line.StartsWith("Sitemap:", StringComparison.OrdinalIgnoreCase) &&
            (line.Contains("http://", StringComparison.OrdinalIgnoreCase) ||
             line.Contains("https://", StringComparison.OrdinalIgnoreCase)))
            ? CheckResult.Pass()
            : CheckResult.Fail("robots.txt missing Sitemap: directive");
    }
}
