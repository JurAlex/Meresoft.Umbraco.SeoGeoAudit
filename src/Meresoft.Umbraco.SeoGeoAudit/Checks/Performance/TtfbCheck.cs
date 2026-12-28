using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks Time to First Byte against the 0.8 s limit.</summary>
public sealed class TtfbCheck : AuditCheckBase
{
    public override string Id => "perf.ttfb";
    public override string Title => "Time to First Byte";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks Time to First Byte against the 0.8 s limit";
    public override string Recommendation => "Cache page responses and reduce server processing time";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var psi = await PerformanceHelpers.GetPsiAsync(ctx, ct);
        if (psi.HasErrors || psi.Ttfb is not { } value)
            return psi.Record(CheckResult.Skip(psi.ErrorMessage ?? "TTFB unavailable"));

        return psi.Record(value > 0.8m ? CheckResult.Fail("TTFB {0:F2}s on {1}, expected < 0.8s", value, ctx.Url) : CheckResult.Pass());
    }
}
