using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks multilingual pages for hreflang links.</summary>
public sealed class HreflangPresentCheck : AuditCheckBase
{
    public override string Id => "tech.hreflang.present";
    public override string Title => "Language alternates";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks multilingual pages for hreflang links";
    public override string Recommendation => "Include alternate links with hreflang for translated pages";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var (_, cultures) = await TechnicalHelpers.SiteAsync(ctx);
        if (cultures.Length < 2)
            return CheckResult.Skip("Single-culture site");

        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        return document.QuerySelector("link[rel~='alternate' i][hreflang]") is null
            ? CheckResult.Fail("missing hreflang on {0} for multilingual site", ctx.Url)
            : CheckResult.Pass();
    }
}
