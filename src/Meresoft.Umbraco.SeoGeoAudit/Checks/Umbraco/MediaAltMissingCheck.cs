using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Finds image media without alternative text.</summary>
public sealed class MediaAltMissingCheck : AuditCheckBase
{
    public override string Id => "umbraco.media.alt-missing";
    public override string Title => "Media alternative text";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Finds image media without alternative text";
    public override string Recommendation => "Fill the alt or umbracoAltText property for the image";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        foreach (var image in await UmbracoHelpers.GetAllMediaAsync(ctx.Services, ct))
        {
            if (!image.ContentType.Alias.Contains("image", StringComparison.OrdinalIgnoreCase))
                continue;

            var hasAlt = image.Properties.Where(p =>
                    p.Alias.Equals("alt", StringComparison.OrdinalIgnoreCase) ||
                    p.Alias.Equals("umbracoAltText", StringComparison.OrdinalIgnoreCase))
                .SelectMany(p => p.Values)
                .Any(v => !string.IsNullOrWhiteSpace((v.EditedValue ?? v.PublishedValue)?.ToString()));
            if (!hasAlt)
                return CheckResult.Fail("Media {0} (id={1}) missing alt text", image.Name ?? string.Empty, image.Id);
        }
        return CheckResult.Pass();
    }
}
