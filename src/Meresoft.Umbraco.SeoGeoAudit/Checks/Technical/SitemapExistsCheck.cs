using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that sitemap.xml returns HTTP 200 with a XML content type.</summary>
public sealed class SitemapExistsCheck : AuditCheckBase
{
    public override string Id => "tech.sitemap.exists";
    public override string Title => "sitemap.xml accessibility";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks that sitemap.xml returns HTTP 200 with a XML content type";
    public override string Recommendation => "Serve /sitemap.xml with the correct MIME type";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync($"{ctx.SiteDomain}/sitemap.xml", ct);
        var type = response.Content.Headers.ContentType?.MediaType;
        return (int)response.StatusCode == 200 && type?.Contains("xml", StringComparison.OrdinalIgnoreCase) == true
            ? CheckResult.Pass()
            : CheckResult.Fail("sitemap.xml not accessible (status {0})", (int)response.StatusCode);
    }
}
