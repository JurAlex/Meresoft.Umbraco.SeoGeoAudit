using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Identifies external scripts in the head that can block parsing.</summary>
public sealed class JsBlockingCheck : AuditCheckBase
{
    public override string Id => "perf.js.blocking";
    public override string Title => "Blocking scripts";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Identifies external scripts in the head that can block parsing";
    public override string Recommendation => "Use defer, async or module scripts where appropriate";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var script = document.QuerySelector("head script[src]:not([defer]):not([async]):not([type='module' i])");
        return script is null ? CheckResult.Pass() : CheckResult.Fail("Blocking script {0} in <head> on {1}", script.GetAttribute("src")!, ctx.Url);
    }
}
