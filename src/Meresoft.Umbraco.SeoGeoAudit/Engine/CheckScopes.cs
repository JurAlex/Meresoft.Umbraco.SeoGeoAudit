namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal enum CheckScope { Installation, Domain, Root, Page }

/// <summary>Scope of each built-in check. Profile comparison needs the page's LocalBusiness markup.</summary>
internal static class CheckScopes
{
    internal static bool Retired(string id) =>
        string.Equals(id, "geo.ai-visibility.chatgpt", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, "geo.ai-visibility.perplexity", StringComparison.OrdinalIgnoreCase);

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
        "tech.http.status-4xx" or
        "tech.http.status-5xx" or
        "tech.robots.ai-crawlers" or
        "tech.robots.exists" or
        "tech.robots.sitemap-link" or
        "tech.robots.valid" or
        "tech.sitemap.consistency" or
        "tech.sitemap.exists" or
        "tech.sitemap.index-bloat" or
        "tech.sitemap.valid" => CheckScope.Domain,

        "tech.domains.multisite" or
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
        "onpage.links.internal-count" or
        "onpage.links.nofollow-internal" or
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
        "schema.organization" or
        "schema.product" or
        "schema.review" or
        "schema.sameas" or
        "schema.validation.empty-fields" or
        "schema.validation.required-fields" or
        "schema.website" or
        "tech.canonical.conflict" or
        "tech.canonical.self" or
        "tech.hreflang.present" or
        "tech.hreflang.reciprocal" or
        "tech.http.redirect-chain" or
        "tech.https.final" or
        "tech.https.mixed-content" or
        "tech.meta-robots.follow" or
        "tech.meta-robots.noindex" => CheckScope.Page,

        _ => throw new InvalidOperationException($"Missing execution scope for {id}.")
    };
}
