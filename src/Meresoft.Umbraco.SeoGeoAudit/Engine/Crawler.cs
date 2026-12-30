using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Builds page contexts from the published Umbraco tree.</summary>
public sealed class Crawler(
    IHttpClientFactory httpFactory,
    IUmbracoContextFactory umbracoContextFactory,
    IServiceProvider services)
{
    /// <summary>Returns selected pages. The caller owns the HTTP clients in the returned contexts.</summary>
    public async Task<IReadOnlyList<AuditContext>> CrawlAsync(AuditOptions options, CancellationToken ct)
    {
        var thresholds = AuditRunner.BuildThresholds(services.GetRequiredService<IOptions<SeoGeoAuditOptions>>().Value);
        var pages = new List<AuditContext>();
        try
        {
            await CrawlAsync(options, target =>
            {
                pages.Add(new AuditContext
                {
                    Page = target.Page, Url = target.Url, SiteDomain = target.Domain, Culture = target.Culture,
                    Http = httpFactory.CreateClient("SeoGeoAudit"), Services = services, Thresholds = thresholds
                });
                return Task.CompletedTask;
            }, ct);
            return pages;
        }
        catch
        {
            foreach (var page in pages)
                page.Http.Dispose();
            throw;
        }
    }

    internal sealed record Target(IPublishedContent Page, IPublishedContent Root, string Url, string Domain, string Culture, bool Home = false);

    // Await the consumer before visiting more nodes so a full audit need not retain the entire tree.
    internal async Task<bool> CrawlAsync(AuditOptions options, Func<Target, Task> consume, CancellationToken ct, ISet<int>? incomplete = null)
    {
        ct.ThrowIfCancellationRequested();
        var seo = services.GetRequiredService<IOptions<SeoGeoAuditOptions>>().Value;
        using var reference = umbracoContextFactory.EnsureUmbracoContext();
        if (reference.UmbracoContext.Content is not { } content) return false;
        var navigation = services.GetRequiredService<IDocumentNavigationQueryService>();
        var urls = services.GetRequiredService<IPublishedUrlProvider>();
        var discovery = services.GetRequiredService<IOptions<SiteDiscoveryOptions>>().Value;
        var seen = new HashSet<(int, int, string, string)>();
        // A site usually starts at its tree root. A bound domain or path starts a site or a language deeper in the tree.
        var bound = (await services.GetRequiredService<IDomainService>().GetAllAsync(false)).Select(d => d.RootContentId).ToHashSet();
        bool truncated = false;

        foreach (var site in await SiteDiscovery.ReadAsync(services, ct))
        {
            if (options.SiteId is int selected && site.Id != selected) continue;
            foreach (var tree in site.Roots)
            {
                if (truncated) return true;
                await VisitAsync(tree, site.Primary);
            }
        }

        return truncated;

        async Task VisitAsync(IPublishedContent node, IPublishedContent root)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var culture in node.Cultures.Keys.Order(StringComparer.OrdinalIgnoreCase).Cast<string?>().DefaultIfEmpty(options.Culture))
            {
                if (options.Culture != null && !string.Equals(culture, options.Culture, StringComparison.OrdinalIgnoreCase)) continue;
                if (!SiteDiscovery.Routable(node, discovery) || !node.IsPublished(culture) || (!seo.Scope.IncludeDrafts && node.IsDraft(culture))) continue;
                if (seo.Scope.ExcludeDocumentTypes.Contains(node.ContentType.Alias, StringComparer.OrdinalIgnoreCase))
                {
                    incomplete?.Add(root.Id);
                    continue;
                }
                var url = node.Url(urls, culture, UrlMode.Absolute);
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" &&
                    !seo.Scope.ExcludePaths.Any(path => MatchesPath(uri.AbsolutePath, path)))
                {
                    if (!seen.Add((root.Id, node.Id, culture ?? "en-US", url))) continue;
                    if (seen.Count > seo.Engine.MaxPagesPerRun) { truncated = true; return; }
                    await consume(new Target(node, root, url, uri.GetLeftPart(UriPartial.Authority), culture ?? "en-US",
                        Security.AuditAccess.Root(node) == node.Id || bound.Contains(node.Id) || uri.AbsolutePath == "/"));
                }
                else incomplete?.Add(root.Id);
            }

            if (!navigation.TryGetChildrenKeys(node.Key, out var keys))
                return;

            foreach (var key in keys.Order())
            {
                if (truncated) break;
                ct.ThrowIfCancellationRequested();
                if (await content.GetByIdAsync(key) is { } child)
                    await VisitAsync(child, root);
                else incomplete?.Add(root.Id);
            }
        }
    }

    internal static bool MatchesPath(string path, string excluded)
    {
        var prefix = excluded.TrimEnd('/');
        return path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
    }
}
