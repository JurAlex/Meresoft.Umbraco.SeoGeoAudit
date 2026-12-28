using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks for a valid publication date.</summary>
public sealed class PublishedDateCheck : AuditCheckBase
{
    public override string Id => "content.published-date";
    public override string Title => "Publication date";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for a valid publication date";
    public override string Recommendation => "Provide the datePublished property in article metadata";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        return ContentHelpers.ExtractDates(document).pub is null
            ? CheckResult.Fail("No published date found on {0}", ctx.Url) : CheckResult.Pass();
    }
}
