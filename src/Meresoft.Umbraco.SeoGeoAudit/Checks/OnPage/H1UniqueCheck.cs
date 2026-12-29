using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks for exactly one H1 element.</summary>
public sealed class H1UniqueCheck : AuditCheckBase
{
    public override string Id => "onpage.h1.unique";
    public override string Title => "Single H1";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for exactly one H1 element";
    public override string Recommendation => "Use one H1 and lower levels for subsections";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var count = OnPageHelpers.GetH1s(document).Count;
        if (count == 0) return CheckResult.NotApplicable("No H1 on the page");
        return count == 1 ? CheckResult.Pass() : CheckResult.Fail("{0} H1 tags on {1}, expected 1", count, ctx.Url);
    }
}
