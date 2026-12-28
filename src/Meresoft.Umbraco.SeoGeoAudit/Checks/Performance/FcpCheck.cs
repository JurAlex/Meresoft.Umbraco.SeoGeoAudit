using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks First Contentful Paint against the 1.8 s limit.</summary>
public sealed class FcpCheck : AuditCheckBase
{
    public override string Id => "perf.fcp";
    public override string Title => "First Contentful Paint";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks First Contentful Paint against the 1.8 s limit";
    public override string Recommendation => "Inline critical styles and defer nonessential scripts";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var psi = await PerformanceHelpers.GetPsiAsync(ctx, ct);
        if (psi.HasErrors || psi.Fcp is not { } value)
            return psi.Record(CheckResult.Skip(psi.ErrorMessage ?? "FCP unavailable"));

        return psi.Record(value > 1.8m ? CheckResult.Fail("FCP {0:F2}s on {1}, expected < 1.8s", value, ctx.Url) : CheckResult.Pass());
    }
}
