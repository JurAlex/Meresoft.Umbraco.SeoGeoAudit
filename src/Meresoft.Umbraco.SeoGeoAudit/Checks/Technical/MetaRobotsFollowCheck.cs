using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Detects nofollow on internal links.</summary>
public sealed class MetaRobotsFollowCheck : AuditCheckBase
{
    public override string Id => "tech.meta-robots.follow";
    public override string Title => "Internal link follow directives";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Detects nofollow on internal links";
    public override string Recommendation => "Remove nofollow from internal links that crawlers should follow";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        var page = new Uri(ctx.Url);
        foreach (var link in document.QuerySelectorAll("a[href][rel~='nofollow' i]"))
        {
            var href = link.GetAttribute("href");
            if (Uri.TryCreate(page, href, out var target) && target.Host == page.Host)
                return CheckResult.Fail("internal link {0} on {1} has nofollow", href!, ctx.Url);
        }
        return CheckResult.Pass();
    }
}
