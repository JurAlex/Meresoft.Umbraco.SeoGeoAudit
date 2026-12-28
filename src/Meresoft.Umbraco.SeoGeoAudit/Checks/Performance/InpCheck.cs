using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks Interaction to Next Paint against the 200 ms limit.</summary>
public sealed class InpCheck : AuditCheckBase
{
    public override string Id => "perf.inp";
    public override string Title => "Interaction to Next Paint";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks Interaction to Next Paint against the 200 ms limit";
    public override string Recommendation => "Break up long tasks and reduce work in event handlers";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var psi = await PerformanceHelpers.GetPsiAsync(ctx, ct);
        if (psi.HasErrors || psi.Inp is not { } value)
            return psi.Record(CheckResult.Skip(psi.ErrorMessage ?? "INP unavailable"));

        return psi.Record(value > 200m ? CheckResult.Fail("INP {0:F0}ms on {1}, expected < 200ms", value, ctx.Url) : CheckResult.Pass());
    }
}
