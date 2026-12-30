using System.Collections.Concurrent;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal enum PageState { Unread, Unknown, Failed, Indexable, Noindex }

/// <summary>Remembers how the audited pages answered. It never sends a request of its own.</summary>
internal sealed class PageSignals
{
    private readonly ConcurrentDictionary<string, PageState> pages = new(StringComparer.Ordinal);

    /// <summary>Collects the links of the pages when a check of this run needs them.</summary>
    internal LinkGraph? Graph { get; set; }

    internal void Track(string url) => pages.TryAdd(new Uri(url).AbsoluteUri, PageState.Unread);

    internal PageState State(string url) => pages.GetValueOrDefault(new Uri(url).AbsoluteUri);

    // Any successful read settles a page. A later failure cannot undo it.
    internal bool Pending(Uri uri) => pages.TryGetValue(uri.AbsoluteUri, out var state) && state is (PageState.Unread or PageState.Unknown or PageState.Failed);

    internal void Failed(Uri uri) => pages.TryUpdate(uri.AbsoluteUri, PageState.Unknown, PageState.Unread);

    internal async Task ReadAsync(Uri uri, HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            if ((int)response.StatusCode is >= 400 and not 429)
            {
                pages.TryUpdate(uri.AbsoluteUri, PageState.Failed, PageState.Unread);
                pages.TryUpdate(uri.AbsoluteUri, PageState.Failed, PageState.Unknown);
            }
            else Failed(uri);
            return;
        }
        var noindex = TechnicalHelpers.HasDirective(response, "noindex");
        if (!noindex || Graph != null)
        {
            try
            {
                using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
                noindex |= TechnicalHelpers.HasNoindex(document);
                Graph?.Collect(uri, response.RequestMessage?.RequestUri ?? uri, document);
            }
            catch (InvalidOperationException)
            {
                // An unsupported charset must not fail checks that never decode the text.
            }
        }
        pages[uri.AbsoluteUri] = noindex ? PageState.Noindex : PageState.Indexable;
    }
}

/// <summary>Finds sites that are closed to search engines as a whole.</summary>
internal sealed class SiteBlockers(AuditRunCache cache, TimeSpan timeout)
{
    private sealed class Site
    {
        internal readonly Dictionary<string, string> Domains = new(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> Pages = new(StringComparer.Ordinal);
    }

    // A site that admits one of these is open even if the wildcard group is closed.
    private static readonly string[] SearchEngines = ["Googlebot", "Bingbot", "YandexBot", "Yandex", "Baiduspider", "DuckDuckBot"];
    private readonly Dictionary<int, Site> sites = [];

    internal int Sites => sites.Count;

    internal void Track(int id, string domain, string culture, string url)
    {
        if (!sites.TryGetValue(id, out var site)) sites[id] = site = new Site();
        site.Domains.TryAdd(domain, culture);
        site.Pages.Add(url);
        cache.Pages.Signals.Track(url);
    }

    internal async Task<IReadOnlyList<ScoreBlocker>> FinishAsync(CancellationToken ct, bool truncated = false, bool filtered = false, ISet<int>? incomplete = null)
    {
        var found = new List<ScoreBlocker>();
        foreach (var (id, site) in sites)
        {
            ct.ThrowIfCancellationRequested();
            var states = site.Pages.Select(cache.Pages.Signals.State).ToHashSet();
            var gap = truncated ? "Page limit reached" : filtered ? "Culture filter applied" :
                incomplete?.Contains(id) == true ? "Incomplete page scope" : null;
            void Add(BlockerReason reason, string? missing) =>
                found.Add(new ScoreBlocker(id, reason) { Possible = missing != null, EvidenceGap = missing });

            if (!states.Contains(PageState.Indexable))
            {
                if (states.Contains(PageState.Noindex))
                    Add(BlockerReason.NoindexEverywhere, gap ?? (states.Count == 1 ? null : "Some pages could not be read"));
                else if (states.Contains(PageState.Failed) || states.Contains(PageState.Unknown))
                    Add(BlockerReason.Unavailable, gap ?? (states.SetEquals([PageState.Failed]) ? null : "Unverified page responses"));
            }

            // Robots evidence is independent of page responses, but depends on domain coverage.
            var closed = true;
            foreach (var (domain, culture) in site.Domains)
                if (closed) closed = await ClosedAsync(domain, culture, ct);
            if (closed) Add(BlockerReason.RobotsDisallowAll, gap);
        }
        return found;
    }

    private async Task<bool> ClosedAsync(string domain, string culture, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            // The robots checks usually have this response in the cache already.
            using var http = cache.Client(culture);
            using var response = await http.GetAsync(domain + "/robots.txt", limit.Token);
            return response.IsSuccessStatusCode && ClosedToAll(await response.Content.ReadAsStringAsync(limit.Token));
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // An unreadable file is not a ban. The robots checks report the failure itself.
            return false;
        }
    }

    internal static bool ClosedToAll(string robots)
    {
        var agents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var closed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rules = false;
        foreach (var line in robots.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n'))
        {
            var parts = line.Split('#', 2)[0].Split(':', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2) continue;
            if (parts[0].Equals("User-agent", StringComparison.OrdinalIgnoreCase))
            {
                if (rules) agents.Clear();
                rules = false;
                agents.Add(parts[1]);
                known.Add(parts[1]);
                continue;
            }
            rules = true;
            if (parts[0].Equals("Disallow", StringComparison.OrdinalIgnoreCase) && parts[1] is ("/" or "/*")) closed.UnionWith(agents);
            if (parts[0].Equals("Allow", StringComparison.OrdinalIgnoreCase) && parts[1].Length > 0) allowed.UnionWith(agents);
        }
        closed.ExceptWith(allowed);
        return closed.Contains("*") && !SearchEngines.Any(bot => known.Contains(bot) && !closed.Contains(bot));
    }
}
