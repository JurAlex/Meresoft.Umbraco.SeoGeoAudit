using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Looks for the first title word in the description or an H1.</summary>
public sealed class TitleKeywordPositionCheck : AuditCheckBase
{
    public override string Id => "onpage.title.keyword-position";
    public override string Title => "Title keyword placement";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Looks for the first title word in the description or an H1";
    public override string Recommendation => "Include the main title keyword naturally in the description or H1";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var keyword = OnPageHelpers.GetTitle(document).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        if (keyword is null)
            return CheckResult.NotApplicable("No title on the page");
        if (OnPageHelpers.GetMetaDescription(document).Length == 0 && OnPageHelpers.GetH1s(document).Count == 0)
            return CheckResult.NotApplicable("No H1 or description to compare");

        var found = OnPageHelpers.GetMetaDescription(document).Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || OnPageHelpers.GetH1s(document).Any(h => h.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        return found ? CheckResult.Pass() : CheckResult.Fail("Title keyword '{0}' not echoed in H1/description", keyword);
    }
}
