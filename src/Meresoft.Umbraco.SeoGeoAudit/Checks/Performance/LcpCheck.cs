using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks Largest Contentful Paint against the 2.5 s limit.</summary>
public sealed class LcpCheck : AuditCheckBase
{
    public override string Id => "perf.lcp";
    public override string Title => "Largest Contentful Paint";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks Largest Contentful Paint against the 2.5 s limit";
    public override string Recommendation => "Prioritize the largest visible image and reduce render-blocking resources";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var psi = await PerformanceHelpers.GetPsiAsync(ctx, ct);
        if (psi.HasErrors || psi.Lcp is not { } value)
            return psi.Record(CheckResult.Skip(psi.ErrorMessage ?? "LCP unavailable"));

        return psi.Record(value > 2.5m ? CheckResult.Fail("LCP {0:F2}s on {1}, expected < 2.5s", value, ctx.Url) : CheckResult.Pass());
    }
}
