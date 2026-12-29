using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Opens the image that social networks show for a page.</summary>
public sealed class OgImageCheck : AuditCheckBase
{
    public override string Id => "onpage.og.image";
    public override string Title => "Open Graph image";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override string Description => "Checks that the Open Graph image has an absolute address and opens as a picture";
    public override string Recommendation => "Use the full address of an existing JPEG, PNG or WebP image";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var value = document.QuerySelectorAll("meta[property='og:image' i],meta[property='og:image:url' i]")
            .Select(meta => meta.GetAttribute("content")?.Trim()).FirstOrDefault(text => !string.IsNullOrEmpty(text));
        if (value == null) return CheckResult.NotApplicable("The page has no Open Graph image");
        if (!Uri.TryCreate(value, UriKind.Absolute, out var image) || image.Scheme is not ("http" or "https"))
            return CheckResult.Fail("The Open Graph image on {0} needs a full address: {1}", ctx.Url, value);
        var external = image.Authority != new Uri(ctx.Url).Authority;
        if (external && !UmbracoHelpers.Scope(ctx.Services).CheckExternalLinks)
            return CheckResult.NotApplicable("The image is on another host, and external addresses are not checked");
        if (!external && TechnicalHelpers.IsExcluded(ctx, image)) return CheckResult.NotApplicable("The image is in an excluded path");

        using var probes = new LinkProbes.Shared(ctx);
        var file = await probes.Links.FileAsync(image, external, ctx.Culture, probes.Links.Start(), ct);
        return file switch
        {
            { State: LinkProbes.State.Broken } => CheckResult.Fail("The Open Graph image {0} on {1} does not open: {2}", value, ctx.Url, file.Problem!),
            { State: LinkProbes.State.Unknown } or { Type: null } => CheckResult.Skip("The Open Graph image could not be checked"),
            { Type: "image/svg+xml" } => CheckResult.Fail("The Open Graph image {0} on {1} is an SVG file, which social networks do not show", value, ctx.Url),
            _ when !file.Type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) =>
                CheckResult.Fail("The Open Graph image {0} on {1} is not a picture: {2}", value, ctx.Url, file.Type),
            _ => CheckResult.Pass()
        };
    }
}
