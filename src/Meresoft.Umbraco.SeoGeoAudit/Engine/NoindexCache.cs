using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>
/// Keeps the robots metadata of sitemap pages for one run. A large site evicts page bodies from the response cache,
/// so without it the indexability check downloads every page again after the duplicate index has read it.
/// </summary>
internal static class NoindexCache
{
    internal sealed record Fact(bool Noindex);

    private static long Weight((string Url, string Culture) key) => 128 + key.Url.Length * 2L;

    internal static void Remember(AuditContext ctx, Uri page, IHtmlDocument document)
    {
        if (ctx.Http is not AuditClient client) return;
        var key = (page.AbsoluteUri, ctx.Culture);
        client.Cache.Noindex.Set(key, new Fact(TechnicalHelpers.HasNoindex(document)), Weight(key));
    }

    internal static async Task<bool> ReadAsync(AuditContext ctx, string url, CancellationToken ct)
    {
        async Task<Fact> LoadAsync()
        {
            using var document = TechnicalHelpers.ParseHtml(await ctx.Http.GetStringAsync(url, ct));
            return new Fact(TechnicalHelpers.HasNoindex(document));
        }
        if (ctx.Http is not AuditClient client || !Uri.TryCreate(url, UriKind.Absolute, out var page))
            return (await LoadAsync()).Noindex;
        var key = (page.AbsoluteUri, ctx.Culture);
        return (await client.Cache.Noindex.GetAsync(key, LoadAsync, _ => Weight(key), ct)).Noindex;
    }
}
