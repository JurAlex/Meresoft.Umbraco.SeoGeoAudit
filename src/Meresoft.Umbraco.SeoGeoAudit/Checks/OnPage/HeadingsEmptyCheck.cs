using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Detects headings without visible text.</summary>
public sealed class HeadingsEmptyCheck : AuditCheckBase
{
    public override string Id => "onpage.headings.empty";
    public override string Title => "Empty headings";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects headings without visible text";
    public override string Recommendation => "Add heading text or remove empty heading elements";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var headings = OnPageHelpers.GetHeadings(document);
        for (var i = 0; i < headings.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(headings[i].text))
                found.Add($"H{headings[i].level}", $"heading {i + 1} of the page", "Empty heading H{0} on {1}", headings[i].level, ctx.Url);
        }
    });
}
