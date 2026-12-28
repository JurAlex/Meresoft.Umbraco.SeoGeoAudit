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

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        foreach (var (level, text) in OnPageHelpers.GetHeadings(document))
        {
            if (string.IsNullOrWhiteSpace(text))
                return CheckResult.Fail("Empty heading H{0} on {1}", level, ctx.Url);
        }
        return CheckResult.Pass();
    }
}
