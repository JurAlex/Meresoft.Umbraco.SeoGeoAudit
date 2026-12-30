using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that a page opens at one of the addresses with and without a trailing slash.</summary>
public sealed class TrailingSlashCheck : AuditCheckBase
{
    private const int Samples = 3;

    public override string Id => "tech.url.trailing-slash";
    public override string Title => "Trailing slash";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override string Description => "Checks that pages do not open both with and without a trailing slash";
    public override string Recommendation => "Redirect one form to the other or name the main address in the canonical link";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var site = new Uri(ctx.SiteDomain);
        var variants = new List<Uri>();
        try
        {
            await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, ct))
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var page) || page.Authority != site.Authority || page.Query.Length > 0 ||
                    page.AbsolutePath == "/" || Path.HasExtension(page.AbsolutePath) || TechnicalHelpers.IsExcluded(ctx, page)) continue;
                var path = page.AbsolutePath;
                variants.Add(new Uri(page.GetLeftPart(UriPartial.Authority) + (path.EndsWith('/') ? path.TrimEnd('/') : path + "/")));
                if (variants.Count == Samples) break;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Xml.XmlException or InvalidDataException)
        {
            return CheckResult.NotApplicable("The sitemap could not be read");
        }
        if (variants.Count == 0) return CheckResult.NotApplicable("The sitemap has no suitable pages of this site");
        return await Violations.CollectAsync(async found =>
        {
            foreach (var variant in variants)
                if (await AddressVariants.ReadAsync(ctx, variant, ct) == AddressVariants.Answer.Duplicate)
                    found.Add(variant.AbsoluteUri, null, "{0} shows the same page as the address in the sitemap without a redirect or a canonical link", variant.AbsoluteUri);
        });
    }
}
