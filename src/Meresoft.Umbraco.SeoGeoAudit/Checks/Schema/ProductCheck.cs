using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Checks product pages and pages displaying a price.</summary>
public sealed class ProductCheck : AuditCheckBase
{
    public override string Id => "schema.product";
    public override string Title => "Product markup";
    public override AuditCategory Category => AuditCategory.Schema;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks product pages and pages displaying a price";
    public override string Recommendation => "Add Product markup with name and offers";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        if (ctx.ProfileName != "product" && !SchemaExtractor.MatchesAlias(ctx, "product") &&
            !SchemaExtractor.PropertyNames(ctx).Contains("price", StringComparer.OrdinalIgnoreCase) &&
            document.QuerySelector("[itemprop='price' i], [data-price], .price, meta[property='product:price:amount' i]") is null)
            return CheckResult.Skip("No product or price detected");

        return SchemaExtractor.HasType(SchemaExtractor.Extract(document, ct).SelectMany(SchemaExtractor.Flatten), "Product")
            ? CheckResult.Pass() : CheckResult.Fail("Product schema missing on {0}", ctx.Url);
    }
}
