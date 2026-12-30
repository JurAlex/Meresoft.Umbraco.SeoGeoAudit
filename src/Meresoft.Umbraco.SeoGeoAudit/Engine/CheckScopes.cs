namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal enum CheckScope { Installation, Domain, Root, Page }

/// <summary>Scope of each built-in check. Profile comparison needs the page's LocalBusiness markup.</summary>
internal static class CheckScopes
{
    internal static bool Retired(string id) =>
        string.Equals(id, "geo.ai-visibility.chatgpt", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, "geo.ai-visibility.perplexity", StringComparison.OrdinalIgnoreCase);

    // Merged into geo.ai-crawlers.allowed. Unlike retired provider checks, stored messages stay readable.
    internal static bool Withdrawn(string id) =>
        string.Equals(id, "tech.robots.ai-crawlers", StringComparison.OrdinalIgnoreCase);

    /// <summary>CMS housekeeping that says nothing about the public site.</summary>
    internal const string DiagnosticId = "umbraco.media.unused";

    internal static bool Diagnostic(string id) => id == DiagnosticId;

    /// <summary>Site checks that read a page of the site rather than the origin of its domain.</summary>
    internal static bool ReadsHomePage(string id) => id is "schema.organization" or "schema.website";

    /// <summary>
    /// Checks whose time depends on the size of the sitemap, the number of links or PageSpeed Insights.
    /// A page audit runs them after it has saved the results of all other checks.
    /// </summary>
    internal static bool Deferred(string id) => id is
        "onpage.links.broken-external" or "onpage.links.broken-internal" or "onpage.og.image" or "onpage.title.unique" or "onpage.description.unique" or "content.duplicate" or "geo.topic-depth" or
        "tech.http.status-4xx" or "tech.http.status-5xx" or "tech.sitemap.consistency" or "tech.sitemap.index-bloat" or "tech.url.trailing-slash" or
        "perf.cls" or "perf.fcp" or "perf.inp" or "perf.lcp" or "perf.ttfb";

    /// <summary>Site checks that need the links of every page. They run at the end of a full audit only.</summary>
    internal static bool AfterCrawl(string id) => id is "tech.links.depth" or "tech.links.inbound" or "tech.links.orphans";
    internal static bool Quick(string id) => IsPage(id) && !Deferred(id) && id != "geo.nap.gbp";

    internal static bool IsPage(string id)
    {
        try { return For(id) == CheckScope.Page; }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>Scope shown in reports. Null for checks that no longer exist.</summary>
    internal static string? Name(string id)
    {
        try { return For(id) is var scope && scope == CheckScope.Root ? "Site" : scope.ToString(); }
        catch (InvalidOperationException) { return null; }
    }

    internal static CheckScope For(string id) => id switch
    {
        "umbraco.content.seo-fields-empty" or
        "umbraco.doctype.no-template" or
        "umbraco.exclude-paths.applied" or
        "umbraco.media.alt-missing" or
        "umbraco.media.unused" or
        "umbraco.published-state.consistency" or
        "umbraco.templates.master-seo-blocks" => CheckScope.Installation,

        "geo.ai-crawlers.allowed" or
        "geo.ai-visibility.gsc" or
        "geo.llms-txt.exists" or
        "geo.llms-txt.valid" or
        "tech.host.www" or
        "tech.http.soft-404" or
        "tech.http.status-4xx" or
        "tech.http.status-5xx" or
        "tech.robots.exists" or
        "tech.robots.sitemap-link" or
        "tech.robots.valid" or
        "tech.sitemap.consistency" or
        "tech.sitemap.exists" or
        "tech.sitemap.index-bloat" or
        "tech.sitemap.valid" or
        "tech.url.trailing-slash" => CheckScope.Domain,

        "tech.domains.multisite" or
        "tech.links.depth" or
        "tech.links.inbound" or
        "tech.links.orphans" or
        "schema.organization" or
        "schema.website" or
        "umbraco.cultures.domains-map" => CheckScope.Root,

        "content.author.present" or
        "content.author.schema" or
        "content.chunkability" or
        "content.citations" or
        "content.duplicate" or
        "content.faq.block" or
        "content.freshness" or
        "content.front-loading" or
        "content.nap-consistency" or
        "content.published-date" or
        "content.question-headings" or
        "content.thin" or
        "content.updated-date" or
        "geo.entity.linking" or
        "geo.nap.gbp" or
        "geo.quotes.data-backed" or
        "geo.structured-summary" or
        "geo.topic-depth" or
        "onpage.breadcrumbs" or
        "onpage.charset" or
        "onpage.description.exists" or
        "onpage.description.length" or
        "onpage.description.unique" or
        "onpage.h1.exists" or
        "onpage.h1.unique" or
        "onpage.headings.empty" or
        "onpage.headings.hierarchy" or
        "onpage.images.alt-empty" or
        "onpage.images.alt-missing" or
        "onpage.lang.attribute" or
        "onpage.links.anchors" or
        "onpage.links.broken-external" or
        "onpage.links.broken-internal" or
        "onpage.links.internal-count" or
        "onpage.links.nofollow-internal" or
        "onpage.og.image" or
        "onpage.og.tags" or
        "onpage.title.exists" or
        "onpage.title.keyword-position" or
        "onpage.title.length" or
        "onpage.title.unique" or
        "onpage.twitter.tags" or
        "onpage.viewport" or
        "perf.cls" or
        "perf.css.blocking" or
        "perf.dom-size" or
        "perf.fcp" or
        "perf.images.dimensions" or
        "perf.images.lazy" or
        "perf.images.oversized" or
        "perf.inp" or
        "perf.js.blocking" or
        "perf.lcp" or
        "perf.no-js.content-accessible" or
        "perf.ttfb" or
        "schema.article" or
        "schema.breadcrumblist" or
        "schema.faqpage" or
        "schema.generation.from-properties" or
        "schema.jsonld.format" or
        "schema.localbusiness" or
        "schema.product" or
        "schema.review" or
        "schema.sameas" or
        "schema.validation.empty-fields" or
        "schema.validation.required-fields" or
        "tech.canonical.conflict" or
        "tech.canonical.self" or
        "tech.canonical.target" or
        "tech.hreflang.present" or
        "tech.hreflang.reciprocal" or
        "tech.http.page-status" or
        "tech.http.redirect-chain" or
        "tech.https.final" or
        "tech.https.mixed-content" or
        "tech.meta-robots.follow" or
        "tech.meta-robots.noindex" => CheckScope.Page,

        _ => throw new InvalidOperationException($"Missing execution scope for {id}.")
    };
}
