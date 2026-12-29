using Meresoft.Umbraco.SeoGeoAudit.Engine;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Shared HTTP, parsing and site selection operations for technical checks.</summary>
public static class TechnicalHelpers
{
    /// <summary>Downloads the current page and requires a successful response.</summary>
    public static async Task<string> FetchHtmlAsync(AuditContext ctx, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ctx.Url);
        using var resp = await ctx.Http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct);
    }

    /// <summary>Parses HTML without loading subresources.</summary>
    public static IHtmlDocument ParseHtml(string html) => new HtmlParser().ParseDocument(html);

    /// <summary>Returns the scheme, host and path without trailing slashes.</summary>
    public static string NormalizeUrl(string url)
    {
        var u = new Uri(url);
        return $"{u.Scheme}://{u.Host}{u.AbsolutePath.TrimEnd('/')}";
    }

    internal static bool IsExcluded(AuditContext ctx, Uri uri)
    {
        var scope = ctx.Services.GetService<IOptions<SeoGeoAuditOptions>>()?.Value.Scope
            ?? new SeoGeoAuditOptions.ScopeOptions();
        return scope.ExcludePaths.Any(path =>
        {
            var prefix = path.TrimEnd('/');
            return uri.AbsolutePath.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                   uri.AbsolutePath.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
        });
    }

    internal static bool HasNoindex(IHtmlDocument document) => HasDirective(document, "noindex");

    internal static bool HasDirective(IHtmlDocument document, string name) =>
        document.QuerySelectorAll("meta[name]").Any(meta =>
            string.Equals(meta.GetAttribute("name"), "robots", StringComparison.OrdinalIgnoreCase) &&
            HasDirective(meta.GetAttribute("content"), name));

    internal static bool HasDirective(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("X-Robots-Tag", out var tags) && tags.Any(value => HasDirective(value, name));

    // "none" stands for noindex and nofollow. A header may name a crawler first, as in "googlebot: noindex".
    private static bool HasDirective(string? value, string name) =>
        (value ?? "").Split(',', StringSplitOptions.TrimEntries).Any(part =>
            // "max-image-preview: none" is a limit with a value.
            !part.StartsWith("max-", StringComparison.OrdinalIgnoreCase) && part.Split([' ', ':']).Any(word =>
                word.Equals(name, StringComparison.OrdinalIgnoreCase) || word.Equals("none", StringComparison.OrdinalIgnoreCase)));

    internal static async Task<string[]> RobotsLinesAsync(AuditContext ctx, CancellationToken ct)
    {
        var text = await ctx.Http.GetStringAsync($"{ctx.SiteDomain}/robots.txt", ct);
        return text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries);
    }

    internal static async IAsyncEnumerable<string> SitemapUrlsAsync(
        AuditContext ctx, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var url in await SitemapCache.ReadAsync(ctx, ct))
        {
            ct.ThrowIfCancellationRequested();
            yield return url;
        }
    }

    /// <summary>Parses XML from the site without DTD processing or external resources.</summary>
    internal static XDocument ParseXml(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true
        });
        return XDocument.Load(reader);
    }

    /// <summary>Most sitemap files read for one site, including the index itself.</summary>
    internal const int MaxSitemapFiles = 500;

    internal static async IAsyncEnumerable<string> ReadMapsAsync(
        AuditContext ctx, [EnumeratorCancellation] CancellationToken ct)
    {
        var pending = new Queue<Uri>();
        var root = new Uri($"{ctx.SiteDomain}/sitemap.xml");
        var seen = new HashSet<Uri> { root };
        pending.Enqueue(root);
        while (pending.TryDequeue(out var map))
        {
            ct.ThrowIfCancellationRequested();
            var xml = ParseXml(await ctx.Http.GetStringAsync(map, ct));
            var index = xml.Root?.Name.LocalName == "sitemapindex";
            foreach (var loc in xml.Descendants().Where(e => e.Name.LocalName == "loc"))
            {
                ct.ThrowIfCancellationRequested();
                var url = loc.Value.Trim();
                if (!index)
                    yield return url;
                else if (Uri.TryCreate(url, UriKind.Absolute, out var child) &&
                         child.Scheme is "http" or "https" && child.Host == root.Host)
                {
                    if (!seen.Add(child)) continue;
                    if (seen.Count > MaxSitemapFiles)
                        throw new InvalidDataException($"Sitemap index lists more than {MaxSitemapFiles} files.");
                    pending.Enqueue(child);
                }
                else
                    throw new InvalidDataException($"Invalid sitemap location: {url}");
            }
        }
    }

    internal static async Task<(int? RootId, string[] Cultures)> SiteAsync(AuditContext ctx)
    {
        var page = ctx.Page;
        var rootId = page?.Path?.Split(',').Select(int.Parse).FirstOrDefault(id => id > 0) ?? page?.Id;
        if (rootId > 0 && rootId != page?.Id &&
            ctx.Services.GetService<IUmbracoContextFactory>() is { } factory)
        {
            using var reference = factory.EnsureUmbracoContext();
            if (reference.UmbracoContext.Content is { } cache)
                page = await cache.GetByIdAsync(rootId.Value) ?? page;
        }

        if (page?.Cultures.Count > 0)
            return (rootId, page.Cultures.Keys.ToArray());

        var languages = ctx.Services.GetService<ILanguageService>();
        return (rootId, languages is null ? [ctx.Culture] :
            (await languages.GetAllAsync()).Select(l => l.IsoCode).ToArray());
    }
}
