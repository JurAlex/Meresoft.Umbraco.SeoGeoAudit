using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks that the first paragraph introduces key information.</summary>
public sealed class FrontLoadingCheck : AuditCheckBase
{
    public override string Id => "content.front-loading";
    public override string Title => "Opening paragraph";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Geo;
    public override bool AutoFixable => false;
    public override string Description => "Checks that the first paragraph introduces key information";
    public override string Recommendation => "Start with at least 20 characters including a title term, number or link";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        var paragraph = ContentHelpers.Main(document).QuerySelector("p");
        var text = paragraph?.TextContent.Trim() ?? string.Empty;
        var terms = ContentHelpers.Words(document.Title ?? string.Empty);
        var useful = text.Length >= 20 && (text.Any(char.IsDigit) || paragraph?.QuerySelector("a[href]") is not null
            || ContentHelpers.Words(text).Intersect(terms, StringComparer.OrdinalIgnoreCase).Any());
        return useful ? CheckResult.Pass() : CheckResult.Fail("First paragraph does not front-load key information on {0}", ctx.Url);
    }
}
