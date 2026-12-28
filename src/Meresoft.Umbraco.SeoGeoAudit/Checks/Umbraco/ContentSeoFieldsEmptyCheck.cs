using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Counts published nodes with empty metadata in a published culture.</summary>
public sealed class ContentSeoFieldsEmptyCheck : AuditCheckBase
{
    public override string Id => "umbraco.content.seo-fields-empty";
    public override string Title => "Empty SEO properties";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Counts published nodes with empty metadata in a published culture";
    public override string Recommendation => "Populate the metaTitle and metaDescription fields and publish the changes";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var count = 0;
        await foreach (var node in UmbracoHelpers.ContentAsync(ctx.Services, ct))
        {
            if (!node.Published)
                continue;

            var fields = node.Properties.Where(p => p.Alias.Equals("metaTitle", StringComparison.OrdinalIgnoreCase)
                || p.Alias.Equals("metaDescription", StringComparison.OrdinalIgnoreCase));
            if (fields.Any(field => field.PropertyType.VariesByCulture()
                ? node.PublishedCultures.Any(c => string.IsNullOrWhiteSpace(field.GetValue(c, published: true)?.ToString()))
                : string.IsNullOrWhiteSpace(field.GetValue(published: true)?.ToString())))
                count++;
        }
        return count > 0 ? CheckResult.Fail("{0} nodes have empty SEO fields (metaTitle/metaDescription)", count) : CheckResult.Pass();
    }
}
