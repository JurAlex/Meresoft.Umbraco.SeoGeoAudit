using System.Text.RegularExpressions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks that images reserve space before loading.</summary>
public sealed class ImagesDimensionsCheck : AuditCheckBase
{
    public override string Id => "perf.images.dimensions";
    public override string Title => "Image dimensions";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks that images reserve space before loading";
    public override string Recommendation => "Set both width and height attributes or declare an inline aspect-ratio";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        foreach (var image in document.QuerySelectorAll("img"))
        {
            if (image.HasAttribute("width") && image.HasAttribute("height"))
                continue;

            var style = image.GetAttribute("style") ?? string.Empty;
            var src = image.GetAttribute("src") ?? string.Empty;
            if (!SafeRegex.IsMatch(style, @"(?:^|;)\s*aspect-ratio\s*:\s*[^;\s]", RegexOptions.IgnoreCase))
                found.Add(src, null, "Image {0} on {1} missing width/height attributes", src, ctx.Url);
        }
    });
}
