using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks for an author name in metadata or a byline.</summary>
public sealed class AuthorPresentCheck : AuditCheckBase
{
    public override string Id => "content.author.present";
    public override string Title => "Author attribution";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for an author name in metadata or a byline";
    public override string Recommendation => "Identify the author in metadata or an author link";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        return string.IsNullOrWhiteSpace(ContentHelpers.ExtractAuthor(document))
            ? CheckResult.Fail("No author found on {0}", ctx.Url) : CheckResult.Pass();
    }
}
