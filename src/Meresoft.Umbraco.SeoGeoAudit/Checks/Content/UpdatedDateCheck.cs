using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks for a valid modification date.</summary>
public sealed class UpdatedDateCheck : AuditCheckBase
{
    public override string Id => "content.updated-date";
    public override string Title => "Update date";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for a valid modification date";
    public override string Recommendation => "Provide the dateModified property in article metadata";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        return ContentHelpers.ExtractDates(document).upd is null
            ? CheckResult.Fail("No updated date found on {0}", ctx.Url) : CheckResult.Pass();
    }
}
