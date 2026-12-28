using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal static class SitemapCache
{
    internal static async Task<string[]> ReadAsync(AuditContext ctx, CancellationToken ct)
    {
        async Task<string[]> LoadAsync()
        {
            var links = new HashSet<string>(StringComparer.Ordinal);
            await foreach (var url in TechnicalHelpers.ReadMapsAsync(ctx, ct)) links.Add(url);
            return links.ToArray();
        }
        return ctx.Http is AuditClient client
            ? await client.Cache.Maps.GetAsync((ctx.SiteDomain, ctx.Culture), LoadAsync,
                urls => 128 + urls.Sum(u => 64L + u.Length * 2), ct)
            : await LoadAsync();
    }
}
