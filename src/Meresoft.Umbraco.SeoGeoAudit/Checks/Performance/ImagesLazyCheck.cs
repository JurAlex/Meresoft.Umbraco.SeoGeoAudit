using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks footer images and images after the first three for lazy loading.</summary>
public sealed class ImagesLazyCheck : AuditCheckBase
{
    public override string Id => "perf.images.lazy";
    public override string Title => "Lazy image loading";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks footer images and images after the first three for lazy loading";
    public override string Recommendation => "Set loading to lazy on these images";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var images = document.QuerySelectorAll("img");
        for (var index = 0; index < images.Length; index++)
        {
            var image = images[index];
            if (index < 3 && image.Closest("footer") is null)
                continue;

            var src = image.GetAttribute("src") ?? string.Empty;
            if (!string.Equals(image.GetAttribute("loading"), "lazy", StringComparison.OrdinalIgnoreCase))
                found.Add(src, null, "Image {0} on {1} may benefit from loading='lazy'", src, ctx.Url);
        }
    });
}
