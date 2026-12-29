using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Compares the description with other sitemap pages.</summary>
public sealed class DescriptionUniqueCheck : AuditCheckBase
{
    public override string Id => "onpage.description.unique";
    public override string Title => "Unique description";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Compares the description with other sitemap pages";
    public override string Recommendation => "Give each page a distinct summary";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        if (OnPageHelpers.GetMetaDescription(document).Length == 0) return CheckResult.NotApplicable("No description on the page");
        var duplicate = await OnPageHelpers.FindDuplicateAsync(ctx, document, OnPageHelpers.GetMetaDescription, ct);
        return duplicate is null ? CheckResult.Pass() : CheckResult.Fail("Description duplicates page {0}", duplicate);
    }
}
