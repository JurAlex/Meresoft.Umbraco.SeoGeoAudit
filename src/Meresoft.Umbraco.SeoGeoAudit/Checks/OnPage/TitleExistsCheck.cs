using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks for a nonempty title.</summary>
public sealed class TitleExistsCheck : AuditCheckBase
{
    public override string Id => "onpage.title.exists";
    public override string Title => "Page title";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for a nonempty title";
    public override string Recommendation => "Add a descriptive title to the page head";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        return OnPageHelpers.GetTitle(document).Length > 0
            ? CheckResult.Pass() : CheckResult.Fail("Title tag missing or empty on {0}", ctx.Url);
    }
}
