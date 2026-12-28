using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks for a nonempty meta description.</summary>
public sealed class DescriptionExistsCheck : AuditCheckBase
{
    public override string Id => "onpage.description.exists";
    public override string Title => "Meta description";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for a nonempty meta description";
    public override string Recommendation => "Write a short summary of the page in the description meta tag";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        return OnPageHelpers.GetMetaDescription(document).Length > 0
            ? CheckResult.Pass() : CheckResult.Fail("Meta description missing on {0}", ctx.Url);
    }
}
