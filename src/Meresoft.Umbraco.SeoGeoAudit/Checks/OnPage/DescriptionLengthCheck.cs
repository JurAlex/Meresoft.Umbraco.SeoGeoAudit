using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks that the description contains 120 to 160 characters.</summary>
public sealed class DescriptionLengthCheck : AuditCheckBase
{
    public override string Id => "onpage.description.length";
    public override string Title => "Description length";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that the description contains 120 to 160 characters";
    public override string Recommendation => "Edit the description to fit the 120–160 character range";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var length = OnPageHelpers.GetMetaDescription(document).Length;
        if (length == 0) return CheckResult.NotApplicable("No description on the page");
        var min = Performance.PerformanceHelpers.Threshold(ctx, "DescriptionLengthMin", 120);
        var max = Performance.PerformanceHelpers.Threshold(ctx, "DescriptionLengthMax", 160);
        return length >= min && length <= max
            ? CheckResult.Pass() : CheckResult.Fail("Description length {0}, expected {1}-{2}", length, min, max);
    }
}
