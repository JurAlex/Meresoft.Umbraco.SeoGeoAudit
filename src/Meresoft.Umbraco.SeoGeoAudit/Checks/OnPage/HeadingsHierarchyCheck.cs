using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Detects skipped levels between consecutive headings.</summary>
public sealed class HeadingsHierarchyCheck : AuditCheckBase
{
    public override string Id => "onpage.headings.hierarchy";
    public override string Title => "Heading hierarchy";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects skipped levels between consecutive headings";
    public override string Recommendation => "Increase heading depth one level at a time";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var headings = OnPageHelpers.GetHeadings(document);
        for (var i = 1; i < headings.Count; i++)
        {
            var previous = headings[i - 1].level;
            var (current, text) = headings[i];
            if (current > previous + 1)
                found.Add($"H{previous} -> H{current}", $"heading {i + 1} of the page: {text}",
                    "Heading level skipped: H{0} -> H{1} on {2}", previous, current, ctx.Url);
        }
    });
}
