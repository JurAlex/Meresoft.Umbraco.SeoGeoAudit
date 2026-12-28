using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Checks the article author relationship in JSON-LD.</summary>
public sealed class AuthorSchemaCheck : AuditCheckBase
{
    public override string Id => "content.author.schema";
    public override string Title => "Structured author attribution";
    public override AuditCategory Category => AuditCategory.Content;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks the article author relationship in JSON-LD";
    public override string Recommendation => "Link the article author to a Person or Organization node";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var html = await TechnicalHelpers.FetchHtmlAsync(ctx, ct);
        using var document = TechnicalHelpers.ParseHtml(html);
        return ContentHelpers.HasArticleAuthor(document)
            ? CheckResult.Pass() : CheckResult.Fail("Author not linked to schema Person/Organization on {0}", ctx.Url);
    }
}
