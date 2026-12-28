using System.Runtime.CompilerServices;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Services;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Reads Umbraco content, document types and media for site audits.</summary>
public static class UmbracoHelpers
{
    /// <summary>Reads media pages from the root and all nested folders.</summary>
    public static async Task<IReadOnlyList<IMedia>> GetAllMediaAsync(IServiceProvider sp, CancellationToken ct = default)
    {
        var service = sp.GetRequiredService<IMediaService>();
        var media = new List<IMedia>();
        var parents = new Queue<int>();
        parents.Enqueue(-1);
        const int size = 10000;
        while (parents.TryDequeue(out var parent))
        {
            for (long page = 0; ; page++)
            {
                ct.ThrowIfCancellationRequested();
                var (items, count) = await Task.Run(() =>
                {
                    var batch = service.GetPagedChildren(parent, page, size, out var total).ToList();
                    return (batch, total);
                }, ct);

                foreach (var item in items)
                {
                    if (item.ContentType.Alias.EndsWith("folder", StringComparison.OrdinalIgnoreCase))
                        parents.Enqueue(item.Id);
                    else
                        media.Add(item);
                }
                if (items.Count == 0 || (page + 1) * size >= count)
                    break;
            }
        }
        return media;
    }

    /// <summary>Returns the declared properties of a document type.</summary>
    public static IEnumerable<IPropertyType> GetDocumentTypeProperties(IServiceProvider sp, int docTypeId) =>
        sp.GetRequiredService<IContentTypeService>().Get(docTypeId)?.PropertyTypes ?? [];

    /// <summary>Checks whether a published culture permits indexing.</summary>
    public static bool IsNodeIndexable(IPublishedContent node) =>
        node.Cultures.Keys.Any(culture =>
        {
            if (!node.IsPublished(culture))
                return false;
            var noIndex = node.GetProperty("noIndex")?.GetValue(culture)?.ToString();
            return noIndex != "1" && !string.Equals(noIndex, "true", StringComparison.OrdinalIgnoreCase);
        });

    internal static SeoGeoAuditOptions.ScopeOptions Scope(IServiceProvider sp) =>
        sp.GetService<IOptions<SeoGeoAuditOptions>>()?.Value.Scope ?? new();

    internal static async IAsyncEnumerable<IContent> ContentAsync(
        IServiceProvider sp, [EnumeratorCancellation] CancellationToken ct)
    {
        var service = sp.GetRequiredService<IContentService>();
        const int size = 500;
        for (long page = 0; ; page++)
        {
            ct.ThrowIfCancellationRequested();
            var (items, count) = await Task.Run(() =>
            {
                var batch = service.GetPagedDescendants(-1, page, size, out var total).ToList();
                return (batch, total);
            }, ct);

            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                if (!item.Trashed)
                    yield return item;
            }
            if (items.Count == 0 || (page + 1) * size >= count)
                yield break;
        }
    }
}
