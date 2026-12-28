using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks Cumulative Layout Shift against the 0.1 limit.</summary>
public sealed class ClsCheck : AuditCheckBase
{
    public override string Id => "perf.cls";
    public override string Title => "Cumulative Layout Shift";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks Cumulative Layout Shift against the 0.1 limit";
    public override string Recommendation => "Reserve space for images, embeds and dynamically inserted content";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var psi = await PerformanceHelpers.GetPsiAsync(ctx, ct);
        if (psi.HasErrors || psi.Cls is not { } value)
            return psi.Record(CheckResult.Skip(psi.ErrorMessage ?? "CLS unavailable"));

        return psi.Record(value > 0.1m ? CheckResult.Fail("CLS {0:F3} on {1}, expected < 0.1", value, ctx.Url) : CheckResult.Pass());
    }
}
