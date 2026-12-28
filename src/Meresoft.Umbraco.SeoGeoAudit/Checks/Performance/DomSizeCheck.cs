using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Compares the number of HTML elements with the configured maximum.</summary>
public sealed class DomSizeCheck : AuditCheckBase
{
    public override string Id => "perf.dom-size";
    public override string Title => "DOM size";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Compares the number of HTML elements with the configured maximum";
    public override string Recommendation => "Simplify deeply nested markup and render fewer elements";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var limit = PerformanceHelpers.Threshold(ctx, "MaxDomSize", new SeoGeoAuditOptions.ThresholdsOptions().MaxDomSize);
        var count = document.All.Length;
        return count > limit ? CheckResult.Fail("DOM has {0} nodes on {1}, expected <= {2}", count, ctx.Url, limit) : CheckResult.Pass();
    }
}
