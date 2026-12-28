using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks the viewport for device width.</summary>
public sealed class ViewportCheck : AuditCheckBase
{
    public override string Id => "onpage.viewport";
    public override string Title => "Responsive viewport";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks the viewport for device width";
    public override string Recommendation => "Set the viewport width to device-width";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var valid = document.QuerySelectorAll("meta[name='viewport' i]").Any(meta =>
            meta.GetAttribute("content")?.Contains("width=device-width", StringComparison.OrdinalIgnoreCase) == true);
        return valid ? CheckResult.Pass() : CheckResult.Fail("Missing or invalid viewport meta on {0}", ctx.Url);
    }
}
