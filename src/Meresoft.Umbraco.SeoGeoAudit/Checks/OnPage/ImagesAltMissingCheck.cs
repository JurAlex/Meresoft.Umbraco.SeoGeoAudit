using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Detects non-decorative images without an alt attribute.</summary>
public sealed class ImagesAltMissingCheck : AuditCheckBase
{
    public override string Id => "onpage.images.alt-missing";
    public override string Title => "Missing alternative text";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Critical;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects non-decorative images without an alt attribute";
    public override string Recommendation => "Describe the image in its alt attribute";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        foreach (var image in OnPageHelpers.GetImages(document))
        {
            if (!image.isDecorative && image.alt is null)
                found.Add(image.src, null, "Image missing alt: {0} on {1}", image.src, ctx.Url);
        }
    });
}
