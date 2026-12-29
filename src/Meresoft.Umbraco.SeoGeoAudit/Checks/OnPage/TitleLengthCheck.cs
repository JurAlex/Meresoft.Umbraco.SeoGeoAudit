using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks that the title contains 50 to 60 characters.</summary>
public sealed class TitleLengthCheck : AuditCheckBase
{
    public override string Id => "onpage.title.length";
    public override string Title => "Title length";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that the title contains 50 to 60 characters";
    public override string Recommendation => "Edit the title to fit the 50–60 character range";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var title = OnPageHelpers.GetTitle(document);
        if (title.Length == 0) return CheckResult.NotApplicable("No title on the page");
        var min = Performance.PerformanceHelpers.Threshold(ctx, "TitleLengthMin", 50);
        var max = Performance.PerformanceHelpers.Threshold(ctx, "TitleLengthMax", 60);
        return title.Length >= min && title.Length <= max
            ? CheckResult.Pass() : CheckResult.Fail("Title length {0}, expected {1}-{2}: '{3}'", title.Length, min, max, title);
    }
}
