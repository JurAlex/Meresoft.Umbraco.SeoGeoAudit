using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Detects more than three stylesheets in the head without media attributes.</summary>
public sealed class CssBlockingCheck : AuditCheckBase
{
    public override string Id => "perf.css.blocking";
    public override string Title => "Blocking stylesheets";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Detects more than three stylesheets in the head without media attributes";
    public override string Recommendation => "Consolidate stylesheets and use media attributes for conditional styles";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var styles = document.QuerySelectorAll("head link[rel~='stylesheet' i]");
        return styles.Length > 3 && !styles.Any(link => link.HasAttribute("media"))
            ? CheckResult.Fail("{0} blocking stylesheets in <head> on {1}", styles.Length, ctx.Url)
            : CheckResult.Pass();
    }
}
