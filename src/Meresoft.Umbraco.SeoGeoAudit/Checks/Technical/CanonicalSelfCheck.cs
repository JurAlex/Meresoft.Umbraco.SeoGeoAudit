using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Requires one canonical link pointing to the current page.</summary>
public sealed class CanonicalSelfCheck : AuditCheckBase
{
    public override string Id => "tech.canonical.self";
    public override string Title => "Self-referencing canonical URL";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Requires one canonical link pointing to the current page";
    public override string Recommendation => "Set one canonical link to the public page URL";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        var links = document.QuerySelectorAll("link[rel~='canonical' i]");
        var href = links.FirstOrDefault()?.GetAttribute("href");
        if (links.Length != 1 || string.IsNullOrWhiteSpace(href) ||
            !Uri.TryCreate(new Uri(ctx.Url), href, out var target) ||
            TechnicalHelpers.NormalizeUrl(target.AbsoluteUri) != TechnicalHelpers.NormalizeUrl(ctx.Url))
            return CheckResult.Fail("missing or non-self canonical on {0}: '{1}'", ctx.Url, href ?? string.Empty);
        return CheckResult.Pass();
    }
}
