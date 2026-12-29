using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Checks image response sizes against the configured limit and the 100 KB limit for other formats.</summary>
public sealed class ImagesOversizedCheck : AuditCheckBase
{
    public override string Id => "perf.images.oversized";
    public override string Title => "Image file size";
    public override AuditCategory Category => AuditCategory.Performance;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks image response sizes against the configured limit and the 100 KB limit for other formats";
    public override string Recommendation => "Compress large images and serve WebP or AVIF where possible";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var document = await OnPageHelpers.LoadAsync(ctx, ct);
        var limit = PerformanceHelpers.Threshold(ctx, "MaxImageSizeKb", new SeoGeoAuditOptions.ThresholdsOptions().MaxImageSizeKb);
        var page = new Uri(ctx.Url);
        var requested = new HashSet<Uri>();
        foreach (var image in document.QuerySelectorAll("img[src]"))
        {
            var src = image.GetAttribute("src");
            if (string.IsNullOrWhiteSpace(src) || !Uri.TryCreate(page, src, out var uri) ||
                uri.Scheme is not ("http" or "https") || !requested.Add(uri))
                continue;

            using var request = new HttpRequestMessage(HttpMethod.Head, uri);
            using var response = await ctx.Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            // A broken image belongs to the broken link check. The size would be that of an error page.
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is not { } bytes)
                continue;

            var modern = uri.AbsolutePath.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ||
                         uri.AbsolutePath.EndsWith(".avif", StringComparison.OrdinalIgnoreCase);
            if (bytes <= limit * 1024L && (modern || bytes <= 100 * 1024L))
                continue;

            var size = Math.Ceiling(bytes / 1024m);
            found.Add(src, $"{size} KB", "Image {0} is {1}KB on {2} (expected < {3}KB or WebP/AVIF)", src, size, ctx.Url, limit);
            if (found.Full) return;
        }
    }, stopsAtLimit: true);
}
