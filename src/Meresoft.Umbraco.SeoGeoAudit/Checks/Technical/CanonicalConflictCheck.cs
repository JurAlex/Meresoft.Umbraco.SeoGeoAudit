using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks for duplicate canonical links and conflicting Open Graph URLs.</summary>
public sealed class CanonicalConflictCheck : AuditCheckBase
{
    public override string Id => "tech.canonical.conflict";
    public override string Title => "Canonical URL consistency";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks for duplicate canonical links and conflicting Open Graph URLs";
    public override string Recommendation => "Keep one canonical link and use the same URL for og:url";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        var links = document.QuerySelectorAll("link[rel~='canonical' i]");
        var href = links.FirstOrDefault()?.GetAttribute("href");
        var page = new Uri(ctx.Url);
        if (links.Length > 1 || (!string.IsNullOrWhiteSpace(href) && Uri.TryCreate(page, href, out var canonical) &&
            document.QuerySelectorAll("meta[property='og:url' i]").Any(meta =>
                string.IsNullOrWhiteSpace(meta.GetAttribute("content")) ||
                !Uri.TryCreate(page, meta.GetAttribute("content"), out var og) || og != canonical)))
            return CheckResult.Fail("conflicting canonical tags on {0}", ctx.Url);
        return CheckResult.Pass();
    }
}
