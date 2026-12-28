using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks for at least three same-host links.</summary>
public sealed class LinksInternalCountCheck : AuditCheckBase
{
    public override string Id => "onpage.links.internal-count";
    public override string Title => "Internal link count";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for at least three same-host links";
    public override string Recommendation => "Link to at least three relevant internal resources";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var count = OnPageHelpers.GetInternalLinks(document, ctx.Url).Count;
        var minimum = Performance.PerformanceHelpers.Threshold(ctx, "MinInternalLinks", 3);
        return count >= minimum ? CheckResult.Pass() : CheckResult.Fail("Only {0} internal links on {1}, expected >= {2}", count, ctx.Url, minimum);
    }
}
