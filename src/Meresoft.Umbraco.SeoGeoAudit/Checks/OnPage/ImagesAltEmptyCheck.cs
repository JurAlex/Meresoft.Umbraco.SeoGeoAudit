using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Detects empty alt attributes on non-decorative images.</summary>
public sealed class ImagesAltEmptyCheck : AuditCheckBase
{
    public override string Id => "onpage.images.alt-empty";
    public override string Title => "Empty alternative text";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects empty alt attributes on non-decorative images";
    public override string Recommendation => "Describe the image in its alt attribute";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        foreach (var image in OnPageHelpers.GetImages(document))
        {
            if (!image.isDecorative && image.alt == "")
                found.Add(image.src, null, "Image with empty alt: {0} on {1}", image.src, ctx.Url);
        }
    });
}
