using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Flags sitemaps with more than five percent noindex pages.</summary>
public sealed class SitemapIndexBloatCheck : AuditCheckBase
{
    public override string Id => "tech.sitemap.index-bloat";
    public override string Title => "Sitemap indexability";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Flags sitemaps with more than five percent noindex pages";
    public override string Recommendation => "Remove noindex pages from the sitemap or allow indexing";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var total = 0;
        var blocked = 0;
        await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, ct))
        {
            using var document = TechnicalHelpers.ParseHtml(await ctx.Http.GetStringAsync(url, ct));
            total++;
            if (TechnicalHelpers.HasNoindex(document))
                blocked++;
        }
        var ratio = total == 0 ? 0m : (decimal)blocked / total;
        return ratio > 0.05m ? CheckResult.Fail("{0} of {1} sitemap URLs ({2:P0}) are not indexable", blocked, total, ratio) : CheckResult.Pass();
    }
}
