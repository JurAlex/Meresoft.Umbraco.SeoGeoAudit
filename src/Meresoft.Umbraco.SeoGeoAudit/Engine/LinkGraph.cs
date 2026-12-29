using System.Net.Http.Headers;
using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Links between the pages of a full audit. They come from pages that other checks have already read.</summary>
internal sealed class LinkGraph(long maxBytes = 64L << 20, int maxExtra = 500)
{
    /// <summary>An audited page. Depth is the number of clicks from the home page, or null when no path leads to it.</summary>
    internal sealed record Page(string Url, int Site, string Domain, bool Home)
    {
        internal int? Depth { get; set; }
        internal HashSet<string> Sources { get; } = new(StringComparer.Ordinal);
    }

    private sealed class Address(Uri uri, string key)
    {
        internal Uri Uri => uri;
        internal string Key => key;
        // Addresses behind nofollow links are never opened by the audit itself.
        internal bool Followed;
    }

    private readonly Lock gate = new();
    private readonly Dictionary<string, Page> pages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Address> addresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Address[]> links = new(StringComparer.Ordinal);
    private long size;

    /// <summary>Some links are missing, so a page without links cannot be told from one whose links were not read.</summary>
    internal bool Incomplete { get; private set; }

    internal IEnumerable<Page> Pages(int site, string domain) =>
        pages.Values.Where(p => p.Site == site && string.Equals(p.Domain, domain, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the home pages lead anywhere. Otherwise the navigation is probably added by a script.</summary>
    internal bool Navigable(int site) => pages.Values.Any(p => p is { Home: false, Depth: not null } && p.Site == site) ||
        pages.Values.All(p => p.Home || p.Site != site);

    internal void Add(Page page)
    {
        lock (gate) pages.TryAdd(Key(new Uri(page.Url)), page);
    }

    /// <summary>Remembers the links of a page. A redirected address leads to its final one.</summary>
    internal void Collect(Uri page, Uri final, IHtmlDocument? document)
    {
        var origin = Uri.TryCreate(final, document?.QuerySelector("base[href]")?.GetAttribute("href"), out var root) ? root : final;
        var found = new List<(Uri Uri, bool Follow)>();
        if (Key(final) != Key(page)) found.Add((final, true));
        foreach (var link in document?.QuerySelectorAll("a[href],area[href]") ?? Enumerable.Empty<AngleSharp.Dom.IElement>())
            if (Uri.TryCreate(origin, link.GetAttribute("href"), out var target) && target.Scheme is "http" or "https")
                found.Add((target, !(link.GetAttribute("rel") ?? "").Split(' ').Contains("nofollow", StringComparer.OrdinalIgnoreCase)));
        lock (gate)
        {
            if (Incomplete) return;
            var targets = new HashSet<Address>();
            foreach (var (uri, follow) in found)
            {
                var url = RunScope.WithoutFragment(uri);
                if (!addresses.TryGetValue(url, out var address))
                {
                    addresses[url] = address = new Address(new Uri(url), Key(uri));
                    size += 512 + 6L * url.Length;
                }
                address.Followed |= follow;
                targets.Add(address);
            }
            links[Key(page)] = [.. targets];
            size += 128 + 8L * targets.Count;
            if (size > maxBytes) Incomplete = true;
        }
    }

    /// <summary>
    /// Opens internal addresses that are not audited pages, such as the second page of a list, and measures the paths.
    /// </summary>
    internal async Task CompleteAsync(HttpClient http, Func<string, bool> unread, Func<Uri, bool> excluded, Func<bool> late, CancellationToken ct)
    {
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct };
        // Reading an audited page through the audit client collects its links.
        await Parallel.ForEachAsync(pages.Values.Where(p => unread(p.Url)).ToArray(), parallel, async (page, token) =>
        {
            if (late()) Incomplete = true;
            else await ReadAsync(http, new Uri(page.Url), false, token);
        });
        var hosts = pages.Values.Select(p => new Uri(p.Url).Authority).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var opened = new HashSet<string>(StringComparer.Ordinal);
        while (!Incomplete)
        {
            var next = addresses.Values.Where(a => a.Followed && hosts.Contains(a.Uri.Authority) && !pages.ContainsKey(a.Key) &&
                    !links.ContainsKey(a.Key) && IsPage(a.Uri) && !excluded(a.Uri))
                .DistinctBy(a => a.Key).Where(a => opened.Add(a.Key)).ToArray();
            if (next.Length == 0) break;
            if (opened.Count > maxExtra || late())
            {
                Incomplete = true;
                break;
            }
            await Parallel.ForEachAsync(next, parallel, async (address, token) => await ReadAsync(http, address.Uri, true, token));
        }
        Measure();
    }

    private async Task ReadAsync(HttpClient http, Uri uri, bool collect, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(uri, ct);
            if (!collect || !response.IsSuccessStatusCode) return;
            using var document = IsHtml(response.Content.Headers.ContentType)
                ? TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct)) : null;
            Collect(uri, response.RequestMessage?.RequestUri ?? uri, document);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // An address that does not open leads nowhere. The link checks report it.
        }
    }

    private void Measure()
    {
        foreach (var (source, targets) in links)
        {
            // Variants of one page, such as ?page=2, count as one source.
            var from = Owner(source);
            foreach (var target in targets)
                if (Owner(target.Key) is var to && to != from && pages.TryGetValue(to, out var page)) page.Sources.Add(from);
        }
        foreach (var site in pages.Values.GroupBy(p => p.Site))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var level = site.Where(p => p.Home).Select(p => Key(new Uri(p.Url))).Where(seen.Add).ToList();
            for (var depth = 0; level.Count > 0; depth++)
            {
                var following = new List<string>();
                foreach (var key in level)
                {
                    if (pages.TryGetValue(key, out var page) && page.Site == site.Key) page.Depth ??= depth;
                    foreach (var target in links.GetValueOrDefault(key) ?? [])
                    {
                        if (seen.Add(target.Key)) following.Add(target.Key);
                        if (Owner(target.Key) is var owner && seen.Add(owner)) following.Add(owner);
                    }
                }
                level = following;
            }
        }
    }

    /// <summary>The audited page behind an address with parameters, otherwise the address itself.</summary>
    private string Owner(string key) =>
        !pages.ContainsKey(key) && key.Split('?', 2) is [var path, _] && pages.ContainsKey(path) ? path : key;

    private static bool IsHtml(MediaTypeHeaderValue? type) =>
        type?.MediaType is not { } name || name.Contains("html", StringComparison.OrdinalIgnoreCase);

    private static bool IsPage(Uri uri) => !uri.Query.Contains("utm_", StringComparison.OrdinalIgnoreCase) &&
        Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() is "" or ".html" or ".htm" or ".aspx" or ".php";

    // Links often differ from the published address in the scheme, letter case or a trailing slash and still lead to the page.
    private static string Key(Uri uri) =>
        (uri.Authority + Uri.UnescapeDataString(uri.AbsolutePath).TrimEnd('/') + uri.Query).ToLowerInvariant();
}
