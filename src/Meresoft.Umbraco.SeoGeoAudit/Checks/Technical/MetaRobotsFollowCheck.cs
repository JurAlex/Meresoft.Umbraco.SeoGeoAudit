using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects nofollow in robots metadata or response headers.</summary>
public sealed class MetaRobotsFollowCheck : AuditCheckBase
{
    public override string Id => "tech.meta-robots.follow";
    public override string Title => "Page follow directive";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Detects nofollow in robots metadata or response headers";
    public override string Recommendation => "Remove nofollow from pages whose links crawlers should follow";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync(ctx.Url, ct);
        response.EnsureSuccessStatusCode();
        using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
        return TechnicalHelpers.HasDirective(response, "nofollow") || TechnicalHelpers.HasDirective(document, "nofollow")
            ? CheckResult.Fail("public page {0} has nofollow", ctx.Url)
            : CheckResult.Pass();
    }
}
