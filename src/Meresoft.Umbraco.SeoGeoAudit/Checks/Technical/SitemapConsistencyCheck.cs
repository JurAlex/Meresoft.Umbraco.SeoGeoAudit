using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Web;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks sitemap URLs against published Umbraco routes and scope exclusions.</summary>
public sealed class SitemapConsistencyCheck : AuditCheckBase
{
    public override string Id => "tech.sitemap.consistency";
    public override string Title => "Sitemap publication consistency";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Checks sitemap URLs against published Umbraco routes and scope exclusions";
    public override string Recommendation => "Remove excluded or unpublished pages from the sitemap";

    protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) => Violations.CollectAsync(async found =>
    {
        using var reference = ctx.Services.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
        var router = ctx.Services.GetRequiredService<IPublishedRouter>();
        void Add(string url, string note) => found.Add(url, note, "sitemap URL {0} does not match any published indexable node", url);
        await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, ct))
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                Add(url, "invalid address");
            else if (TechnicalHelpers.IsExcluded(ctx, uri))
                Add(url, "excluded path");
            else
            {
                var builder = await router.CreateRequestAsync(uri);
                var request = await router.RouteRequestAsync(builder, new RouteRequestOptions(RouteDirection.Inbound));
                if (request.ResponseStatusCode >= 400 || request.PublishedContent?.IsPublished(request.Culture) != true)
                    Add(url, "no published document");
            }
        }
    });
}
