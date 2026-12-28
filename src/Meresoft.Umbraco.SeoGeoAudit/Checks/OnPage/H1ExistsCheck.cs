using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks for at least one H1 element.</summary>
public sealed class H1ExistsCheck : AuditCheckBase
{
    public override string Id => "onpage.h1.exists";
    public override string Title => "Main heading";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for at least one H1 element";
    public override string Recommendation => "Add an H1 containing the main page heading";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        return OnPageHelpers.GetH1s(document).Count >= 1
            ? CheckResult.Pass() : CheckResult.Fail("No H1 on {0}", ctx.Url);
    }
}
