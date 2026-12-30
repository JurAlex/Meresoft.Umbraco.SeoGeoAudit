using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks article and blog pages for article metadata.</summary>
public sealed class ArticleCheck : AuditCheckBase
{
    public override string Id => "schema.article";
    public override string Title => "Article markup";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks article and blog pages for article metadata";
    public override string Recommendation => "Add an Article or BlogPosting node";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        if (ctx.ProfileName != "article" && !SchemaExtractor.MatchesAlias(ctx, "article", "blog", "post") &&
            !SchemaExtractor.PropertyNames(ctx).Contains("author", StringComparer.OrdinalIgnoreCase))
            return CheckResult.Skip("Not an article page");

        return SchemaExtractor.HasType(await SchemaExtractor.NodesAsync(ctx, ct), "Article", "BlogPosting")
            ? CheckResult.Pass() : CheckResult.Fail("Article schema missing on article page {0}", ctx.Url);
    }
}
