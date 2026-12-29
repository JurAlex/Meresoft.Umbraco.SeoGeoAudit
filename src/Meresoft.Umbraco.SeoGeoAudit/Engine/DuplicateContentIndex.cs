using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal sealed class DuplicateContentIndex
{
    private readonly Dictionary<string, List<Uri>> titles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Uri>> descriptions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Uri>> words = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Uri>> postings = new();
    private readonly Dictionary<Uri, int> counts = new();
    private long size = 256, texts;
    private bool oversized, textsOversized;

    private void Add(Dictionary<string, List<Uri>> index, string value, Uri url)
    {
        if (!index.TryGetValue(value, out var links))
        {
            index[value] = links = [];
            size += 192 + value.Length * 2L;
        }
        links.Add(url);
        size += 24;
    }

    internal static async Task<DuplicateContentIndex> GetAsync(AuditContext ctx, CancellationToken ct, long limit = 128L << 20)
    {
        async Task<DuplicateContentIndex> BuildAsync()
        {
            var index = new DuplicateContentIndex();
            var page = new Uri(ctx.Url);
            await foreach (var url in TechnicalHelpers.SitemapUrlsAsync(ctx, ct))
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var target) || target.Host != page.Host ||
                    target.Scheme is not ("http" or "https") || index.counts.ContainsKey(target)) continue;
                var html = await ctx.Http.GetStringAsync(target, ct);
                using var document = TechnicalHelpers.ParseHtml(html);
                NoindexCache.Remember(ctx, target, document);
                var title = OnPageHelpers.GetTitle(document);
                index.Add(index.titles, title, target);
                index.Add(index.descriptions, OnPageHelpers.GetMetaDescription(document), target);
                foreach (var word in ContentHelpers.Words(title).Distinct(StringComparer.OrdinalIgnoreCase))
                    index.Add(index.words, word, target);
                index.counts[target] = 0;
                index.size += 512 + url.Length * 2L;
                if (!index.textsOversized)
                {
                    var shingles = ContentHelpers.ComputeShingles(ContentHelpers.ExtractMainText(html));
                    index.counts[target] = shingles.Count;
                    var before = index.size;
                    foreach (var hash in shingles) index.Add(index.postings, hash, target);
                    index.texts += index.size - before;
                }
                if (index.size > limit && !index.textsOversized)
                {
                    // Texts take almost all of the space. Titles and descriptions stay comparable without them.
                    index.textsOversized = true;
                    index.postings.Clear();
                    index.postings.TrimExcess();
                    index.size -= index.texts;
                }
                // The run remembers the outcome so that the other checks do not read the site again to repeat it.
                if (index.size > limit) return new DuplicateContentIndex { oversized = true };
            }
            return index;
        }
        var result = ctx.Http is AuditClient client
            ? await client.Cache.Indexes.GetAsync((ctx.SiteDomain, ctx.Culture), BuildAsync, i => i.size, ct)
            : await BuildAsync();
        return result.oversized ? throw TooLarge() : result;
    }

    private static InvalidDataException TooLarge() => new("Duplicate index exceeds 128 MiB");

    private static string PathKey(Uri url) => url.AbsolutePath.TrimEnd('/') + url.Query;

    internal string? Duplicate(Uri page, string value, bool title) =>
        (title ? titles : descriptions).GetValueOrDefault(value)?.FirstOrDefault(u => PathKey(u) != PathKey(page))?.AbsoluteUri;

    internal int Related(Uri page, IEnumerable<string> keywords) =>
        keywords.SelectMany(k => words.GetValueOrDefault(k) ?? []).GroupBy(u => u)
            .Where(g => g.Count() >= 2).Select(g => PathKey(g.Key)).Where(k => k != PathKey(page))
            .Distinct().Take(3).Count();

    internal (Uri Url, double Score)? Similar(Uri page, HashSet<string> source, CancellationToken ct)
    {
        if (textsOversized) throw TooLarge();
        var shared = new Dictionary<Uri, int>();
        foreach (var hash in source)
        {
            ct.ThrowIfCancellationRequested();
            if (postings.TryGetValue(hash, out var matches))
                foreach (var url in matches) shared[url] = shared.GetValueOrDefault(url) + 1;
        }
        foreach (var (url, overlap) in shared)
        {
            if (PathKey(url) == PathKey(page)) continue;
            var score = (double)overlap / (source.Count + counts[url] - overlap);
            if (score > 0.7) return (url, score);
        }
        return null;
    }
}
