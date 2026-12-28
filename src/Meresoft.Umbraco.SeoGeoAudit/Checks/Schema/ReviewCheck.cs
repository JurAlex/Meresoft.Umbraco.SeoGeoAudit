using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks review authors, ratings and aggregate counts.</summary>
public sealed class ReviewCheck : AuditCheckBase
{
    public override string Id => "schema.review";
    public override string Title => "Review and rating fields";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks review authors, ratings and aggregate counts";
    public override string Recommendation => "Supply the missing author, rating or review count";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var nodes = await SchemaExtractor.NodesAsync(ctx, ct);
        foreach (var node in nodes)
        {
            if (!SchemaExtractor.HasType([node], "Review", "AggregateRating"))
                continue;

            var required = node.Type.Equals("Review", StringComparison.OrdinalIgnoreCase)
                ? new[] { "author", "reviewRating" } : new[] { "ratingValue", "reviewCount" };
            if (SchemaValidator.ValidateRequired(node).Count > 0 || SchemaValidator.ValidateEmpty(node).Intersect(required).Any())
                return CheckResult.Fail("Review/AggregateRating schema incomplete on {0}", ctx.Url);
        }
        return CheckResult.Pass();
    }
}
