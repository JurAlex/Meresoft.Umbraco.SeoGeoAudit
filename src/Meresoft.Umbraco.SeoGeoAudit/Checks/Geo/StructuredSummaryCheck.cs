using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Checks pages longer than 1000 words for a summary block.</summary>
public sealed class StructuredSummaryCheck : AuditCheckBase
{
    public override string Id => "geo.structured-summary";
    public override string Title => "Structured summary";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks pages longer than 1000 words for a summary block";
    public override string Recommendation => "Add a concise summary or key points section";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        var words = ContentHelpers.CountWords(html);
        if (words <= 1000)
            return CheckResult.Skip("At most 1000 words");

        using var document = TechnicalHelpers.ParseHtml(html);
        return GeoHelpers.ExtractStructuredSummary(document)
            ? CheckResult.Pass() : CheckResult.Fail("Long page {0} ({1} words) has no summary/TL;DR block", ctx.Url, words);
    }
}
