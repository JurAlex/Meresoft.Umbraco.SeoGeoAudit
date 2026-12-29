using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using System.Text.RegularExpressions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Checks long content for numeric facts, quotations or citations.</summary>
public sealed class QuotesDataBackedCheck : AuditCheckBase
{
    public override string Id => "geo.quotes.data-backed";
    public override string Title => "Supporting facts and quotations";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks long content for numeric facts, quotations or citations";
    public override string Recommendation => "Support key claims with figures, quotations or citations";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        if (ContentHelpers.CountWords(html) < 500)
            return CheckResult.Skip("Fewer than 500 words");

        using var document = TechnicalHelpers.ParseHtml(html);
        var main = ContentHelpers.Main(document);
        var facts = SafeRegex.Count(ContentHelpers.ReadText(main), @"\b\d+(?:[.,]\d+)*\b");
        return facts >= 3 || main.QuerySelector("blockquote, cite") is not null
            ? CheckResult.Pass() : CheckResult.Fail("Content lacks data-backed facts on {0}", ctx.Url);
    }
}
