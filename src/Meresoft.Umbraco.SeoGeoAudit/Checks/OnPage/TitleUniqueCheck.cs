using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Compares the title with other sitemap pages.</summary>
public sealed class TitleUniqueCheck : AuditCheckBase
{
    public override string Id => "onpage.title.unique";
    public override string Title => "Unique title";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Compares the title with other sitemap pages";
    public override string Recommendation => "Write a distinct title for each page";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        if (OnPageHelpers.GetTitle(document).Length == 0) return CheckResult.NotApplicable("No title on the page");
        var duplicate = await OnPageHelpers.FindDuplicateAsync(ctx, document, OnPageHelpers.GetTitle, ct);
        return duplicate is null
            ? CheckResult.Pass() : CheckResult.Fail("Title '{0}' duplicates page {1}", OnPageHelpers.GetTitle(document), duplicate);
    }
}
