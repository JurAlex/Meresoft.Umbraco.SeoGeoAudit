using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal sealed class SiteDiscoveryOptions
{
    public Dictionary<int, int> RootMappings { get; set; } = [];
    public string[] RoutedDocumentTypes { get; set; } = [];
}

internal sealed record AuditSite(IPublishedContent Primary, string Name, IPublishedContent[] Roots)
{
    internal int Id => Primary.Id;
    internal bool Contains(int id) => Roots.Any(root => root.Id == id);
    internal int[] Ids => Roots.Select(root => root.Id).ToArray();
}

// A tree root is a permission boundary. Multiple trees can publish to the same site.
internal static class SiteDiscovery
{
    internal static bool Routable(IPublishedContent node, SiteDiscoveryOptions options) =>
        node.TemplateId > 0 || options.RoutedDocumentTypes.Contains(node.ContentType.Alias, StringComparer.OrdinalIgnoreCase);

    internal static async Task<AuditSite[]> ReadAsync(IServiceProvider services, CancellationToken ct)
    {
        var navigation = services.GetRequiredService<IDocumentNavigationQueryService>();
        using var reference = services.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
        if (reference.UmbracoContext.Content is not { } cache || !navigation.TryGetRootKeys(out var keys)) return [];
        var urls = services.GetRequiredService<IPublishedUrlProvider>();
        var options = services.GetService<IOptions<SiteDiscoveryOptions>>()?.Value ?? new SiteDiscoveryOptions();
        var scope = services.GetRequiredService<IOptions<SeoGeoAuditOptions>>().Value.Scope;
        var domains = services.GetService<IDomainService>() is { } service
            ? (await service.GetAllAsync(false)).ToLookup(d => d.RootContentId) : null;
        var roots = new List<(IPublishedContent Root, Uri Address, bool Bound, string Group)>();
        foreach (var key in keys.Order())
        {
            ct.ThrowIfCancellationRequested();
            if (await cache.GetByIdAsync(key) is not { } root) continue;
            var address = await FirstAddress(root);
            if (address == null) continue;
            var bindings = domains?[root.Id].ToArray() ?? [];
            // Explicit path bindings (e.g. /brand-a and /brand-b) are independent sites.
            var separate = bindings.Any(d => Uri.TryCreate(d.DomainName.Contains("://") ? d.DomainName :
                "https://" + d.DomainName, UriKind.Absolute, out var uri) && uri.AbsolutePath != "/");
            roots.Add((root, address, bindings.Length > 0, separate ? $"root:{root.Id}" : address.Authority));
        }

        var groups = roots.GroupBy(x => x.Group, StringComparer.OrdinalIgnoreCase);
        var assignments = new Dictionary<int, int>();
        foreach (var group in groups)
        {
            var primary = group.Where(x => !options.RootMappings.ContainsKey(x.Root.Id))
                .OrderByDescending(x => x.Bound).ThenByDescending(x => x.Root.TemplateId > 0)
                .ThenBy(x => x.Root.Id).FirstOrDefault();
            foreach (var entry in group)
                assignments[entry.Root.Id] = options.RootMappings.TryGetValue(entry.Root.Id, out var id)
                    ? id : primary.Root.Id;
        }
        return roots.GroupBy(x => assignments[x.Root.Id]).OrderBy(g => g.Key).Select(group =>
        {
            var main = group.FirstOrDefault(x => x.Root.Id == group.Key);
            if (main.Root == null) throw new InvalidOperationException("Site mapping requires a published primary root in the same group.");
            var name = main.Group.StartsWith("root:", StringComparison.Ordinal) || roots.Any(x =>
                x.Address.Authority == main.Address.Authority && assignments[x.Root.Id] != group.Key)
                ? $"{main.Address.Authority} / {main.Root.Name}" : main.Address.Authority;
            return new AuditSite(main.Root, name, group.Select(x => x.Root).ToArray());
        }).ToArray();

        async Task<Uri?> FirstAddress(IPublishedContent node)
        {
            ct.ThrowIfCancellationRequested();
            if (Routable(node, options) && !scope.ExcludeDocumentTypes.Contains(node.ContentType.Alias, StringComparer.OrdinalIgnoreCase))
                foreach (var culture in node.Cultures.Keys.Order(StringComparer.OrdinalIgnoreCase).Cast<string?>().DefaultIfEmpty())
                    if (node.IsPublished(culture) && (scope.IncludeDrafts || !node.IsDraft(culture)) &&
                        Uri.TryCreate(node.Url(urls, culture, UrlMode.Absolute), UriKind.Absolute, out var uri) &&
                        uri.Scheme is "http" or "https" && !scope.ExcludePaths.Any(path => Crawler.MatchesPath(uri.AbsolutePath, path)))
                        return uri;
            if (navigation.TryGetChildrenKeys(node.Key, out var children))
                foreach (var child in children.Order())
                    if (await cache.GetByIdAsync(child) is { } page && await FirstAddress(page) is { } address)
                        return address;
            return null;
        }
    }

    // Older reports stored physical root IDs. Keep their rows intact and expand read filters only.
    internal static async Task<int[]> ReportIdsAsync(IServiceProvider services, int siteId, CancellationToken ct) =>
        (await ReadAsync(services, ct)).FirstOrDefault(site => site.Id == siteId)?.Ids ?? [siteId];

    internal static async Task<int> ForPageAsync(IServiceProvider services, IPublishedContent page, CancellationToken ct)
    {
        var root = AuditAccess.Root(page);
        return (await ReadAsync(services, ct)).FirstOrDefault(s => s.Contains(root))?.Id ?? root;
    }
}
