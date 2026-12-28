using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks the main text against the configured word minimum.</summary>
public sealed class ThinCheck : AuditCheckBase
{
    public override string Id => "content.thin";
    public override string Title => "Content length";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks the main text against the configured word minimum";
    public override string Recommendation => "Expand the main text with useful detail";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        var minimum = ctx.Thresholds.TryGetValue("MinContentWords", out var value) && int.TryParse(value, out var limit)
            ? limit : new SeoGeoAuditOptions.ThresholdsOptions().MinContentWords;
        var count = ContentHelpers.CountWords(html);
        return count < minimum ? CheckResult.Fail("Content has only {0} words, expected >= {1}", count, minimum) : CheckResult.Pass();
    }
}
