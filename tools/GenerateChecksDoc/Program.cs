using System.Reflection;
using System.Text;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;

using var services = new ServiceCollection().AddSeoGeoAuditChecks().BuildServiceProvider();
var registry = new AuditCheckRegistry(services.GetServices<IAuditCheck>());
var checks = registry.GetAll().OrderBy(c => c.Category).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
var assembly = typeof(AuditCheckRegistry).Assembly;
var concrete = assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract).ToArray();
if (checks.Count != 107 || !concrete.Where(typeof(IAuditCheck).IsAssignableFrom).ToHashSet()
    .SetEquals(checks.Select(c => c.GetType())))
    throw new InvalidOperationException("The assembly and registry must contain the same 107 checks.");

const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
var classifier = assembly.GetType(typeof(AuditRunner).Namespace + ".FindingClassification", true)!;
var scopes = assembly.GetType(typeof(AuditRunner).Namespace + ".CheckScopes", true)!;
var rules = Rules().Split('\n', StringSplitOptions.RemoveEmptyEntries)
    .Select(line => line.Trim().Split(' ', 2)).ToDictionary(pair => pair[0], pair => pair[1]);
var ids = checks.Select(c => c.Id).ToHashSet();
if (!ids.SetEquals(rules.Keys) || !ids.SetEquals((IEnumerable<string>)classifier.GetProperty("KnownChecks", flags)!.GetValue(null)!))
    throw new InvalidOperationException("Check IDs, evaluation rules and routing rules must match.");

string Metadata(IAuditCheck check)
{
    var status = AuditStatus.Failed;
    var priority = classifier.GetMethod("Priority", flags)!.Invoke(null, [status, check.Severity]);
    var row = new AuditRunCheckResult { CheckId = check.Id, DocumentId = 1, Status = status };
    var target = classifier.GetMethod("Target", flags)!;
    if (priority is not ("P1" or "P2" or "P3" or "R") || target.Invoke(null, [row, null]) is not "Developer")
        throw new InvalidOperationException(check.Id);
    var route = target.Invoke(null, [row, "confirmed"]) switch
    {
        "Umbraco" => "Umbraco UI if confirmed, otherwise Developer",
        "Developer" => "Developer",
        _ => throw new InvalidOperationException(check.Id)
    };
    return $"{check.Category} | {check.Severity} | {check.AppliesTo} | {priority} | {route}";
}

var doc = new StringBuilder("""
# SEO and GEO check catalog

[User guide](user-guide.md) · [Scoring and coverage](user-guide.md#scoring-and-coverage) · [Configuration](configuration.md) · [Provider setup](integrations.md)

Use the ID from a finding to locate its rule. Priority and resolution target apply only to failures. A confirmed field requires a document and evidence that the template uses its value. Developer means that someone should investigate the implementation. Editors may still own the underlying content.

Priority R marks a recommendation. It has no weight in the score. A document type's [audit profile](configuration.md#audit-profiles) can make a page check not applicable.

The scope below describes a full crawl. Page means each published document and language, Domain means each distinct origin, Root means each site and origin pair, and Installation runs once in a global crawl. Quick runs a subset of page checks. Complete includes domain and root checks except the three link graph checks, which require a full crawl. See [execution scopes](architecture.md#tree-traversal).

Limits are fixed unless a setting is named. HTML checks inspect the server response before JavaScript executes. A check can stop at its first finding. A passing heuristic cannot guarantee ranking, indexing, rich results or citation by a search engine.

| ID | Title | Category | Severity | AppliesTo | Priority | Resolution target |
|---|---|---|---|---|---|---|
""").AppendLine();
foreach (var c in checks)
    doc.AppendLine($"| [`{c.Id}`](#{c.Id.Replace(".", "")}) | {c.Title} | {Metadata(c)} |");
foreach (var group in checks.GroupBy(c => c.Category))
{
    doc.AppendLine().AppendLine($"## {group.Key} ({group.Count()})");
    foreach (var c in group)
    {
        var scope = scopes.GetMethod("For", flags)!.Invoke(null, [c.Id]);
        doc.AppendLine().AppendLine($"### {c.Id}").AppendLine()
            .AppendLine($"**{c.Title}** · {scope} · {Metadata(c).Replace(" | ", " · ")}").AppendLine()
            .AppendLine(rules[c.Id]).AppendLine().AppendLine($"**Recommendation** — {c.Recommendation}");
    }
}
Console.Write(doc.ToString().ReplaceLineEndings("\n"));

// Each line describes the observable behavior, including fixed thresholds and skip conditions.
static string Rules() => """
schema.article Require Article or BlogPosting for the article profile or when the document type alias contains article, blog or post, or a property is named author. Skip other pages.
schema.breadcrumblist Require a BreadcrumbList node. Visible HTML breadcrumbs alone satisfy only the separate on-page alternative.
schema.faqpage Require FAQPage for a question in a details summary, a section heading containing FAQ or Frequently asked questions, a .faq or #faq element, an itemtype ending in FAQPage, or existing FAQ schema. Skip when no signal is present.
schema.generation.from-properties Fail on a literal `{{` in a JSON-LD block or a string value exactly equal to a CMS property alias. This detects possible unexpanded placeholders but cannot prove how the view was written.
schema.jsonld.format Require at least one script with the application/ld+json media type. Presence alone passes this test. Only parsed blocks contribute typed nodes to the other schema tests. Arrays, nested objects, @graph and multiple @type values are supported.
schema.localbusiness Require LocalBusiness if the type alias includes contact, location or branch, a phone or address is detected, a property is named phone, telephone or address, or markup contains an address element, tel link or telephone/address itemprop. Otherwise skip.
schema.organization Require an Organization node in the JSON-LD of one page per site and origin: the first page of the crawl, normally the home page.
schema.product Require Product for the product profile, a type alias containing product, a price property, or HTML with price itemprop, data-price, .price or product:price:amount metadata. Otherwise skip.
schema.review Each Review needs author and reviewRating. Each AggregateRating needs ratingValue and reviewCount. Missing or empty values fail. Absence of both types passes.
schema.sameas Require a sameAs array on at least one typed node with an absolute HTTP or HTTPS URL. A single scalar URL does not satisfy this rule.
schema.validation.empty-fields Fail if a property on any typed node is null, a blank string, an empty array or an empty object. Zero and false are valid here.
schema.validation.required-fields Check property presence by exact name. Organization and WebSite need name and url. BreadcrumbList needs itemListElement. Article and BlogPosting need headline, author and datePublished. Product needs name and offers. FAQPage needs mainEntity. LocalBusiness needs name, address and telephone. Review needs author and reviewRating. AggregateRating needs ratingValue and reviewCount. Other types have no required list.
schema.website Require a WebSite node in the JSON-LD of one page per site and origin: the first page of the crawl, normally the home page.
perf.cls Cumulative Layout Shift measures visual movement. Pass at or below 0.1 (unitless). Skip if PageSpeed cannot supply this metric.
perf.css.blocking Fail when the head contains more than three stylesheet links and none has a media attribute.
perf.dom-size Count all elements in the parsed document. Pass at or below `MaxDomSize` (1,500 by default).
perf.fcp First Contentful Paint measures time to the first visible content. Pass at or below 1.8 seconds. Skip if unavailable from PageSpeed.
perf.images.dimensions Every image needs both width and height attributes or a nonempty inline aspect-ratio declaration. External stylesheets are not evaluated.
perf.images.lazy Require loading="lazy" from the fourth image onward and on every footer image, including images among the first three. Document order approximates visibility.
perf.images.oversized Use HEAD Content-Length for HTTP(S) image sources. Ignore missing lengths and error responses. Fail above `MaxImageSizeKb` (200 by default, 1 KB = 1,024 bytes). Paths other than .webp and .avif also fail above 100 KB, even with a higher configured limit.
perf.inp Interaction to Next Paint measures responsiveness. Pass at or below 200 milliseconds. Skip if unavailable from PageSpeed.
perf.js.blocking Fail on an external script in the head unless it has defer, async or type="module".
perf.lcp Largest Contentful Paint measures when the largest content element renders. Pass at or below 2.5 seconds. Skip if unavailable from PageSpeed.
perf.no-js.content-accessible Remove script and noscript. Fail below 200 main-text characters when an application mount exists (`#app`, `#root`, `#__next`, `#__nuxt`, `#svelte`, app-root, ng-app, data-reactroot or data-v-app).
perf.ttfb Time to First Byte measures the wait for the first response byte. Pass at or below 0.8 seconds. Skip if unavailable from PageSpeed.
geo.ai-crawlers.allowed Fail on a root Disallow rule for * or any of GPTBot, ClaudeBot, PerplexityBot, Google-Extended, CCBot and Bytespider. This reads robots.txt locally without querying an AI provider.
geo.ai-visibility.gsc Pass if Search Console reports positive brand mentions or impressions. Zero for both fails. Disabled integration or an unavailable generative report skips. A request failure can yield Error. Daily web analytics are independent.
geo.entity.linking Require at least two distinct absolute HTTP(S) Organization sameAs URLs, scalar or array, on these hosts or their subdomains — wikipedia.org, wikidata.org, crunchbase.com, linkedin.com, bloomberg.com, facebook.com, instagram.com, youtube.com, twitter.com, x.com, tiktok.com, threads.net, vk.com, t.me, pinterest.com or github.com.
geo.llms-txt.exists Require HTTP 200 from /llms.txt at the site origin.
geo.llms-txt.valid Skip unless /llms.txt returns 200. Require at least one Markdown link under a level 1–6 heading. Each parsed link must be HTTP(S) or root-relative with a single leading slash and no backslash.
geo.nap.gbp Compare the first LocalBusiness with the mapped Business Profile. Compare name and address as uppercase letters and digits, phone as digits only. Join streetAddress, addressLocality, addressRegion, postalCode and addressCountry in that order. Skip when disabled, unmapped, assigned to another site or missing schema or profile.
geo.quotes.data-backed Skip below 500 words. Require at least three numeric occurrences in main text or a blockquote or cite element. The test does not verify the accuracy of claims.
geo.structured-summary Skip at 1,000 words or fewer. Longer pages need an aside, or a section or div with class summary, tldr or key-points.
geo.topic-depth Require three other sitemap paths each sharing at least two distinct title words of two or more characters with this title. Comparison ignores case. A title with fewer than two keywords fails. Not applicable without a title.
tech.canonical.conflict Fail on multiple canonical links or when a valid canonical and any og:url resolve to different URLs relative to the page. The separate self check catches an absent canonical.
tech.canonical.self Require exactly one nonblank canonical href. Resolve it against the page and compare scheme, host and path after trimming trailing slashes. Port, query and fragment do not participate. Not applicable when tech.canonical.target reports the same URL or tech.canonical.conflict reports repeated tags.
tech.canonical.target Take the single canonical URL on the same host. One equal to the final page URL passes without a request. Otherwise read it once per run without following redirects and fail on HTTP 400 or above, a redirect or noindex. Not applicable to a missing, repeated or external canonical and to an audited page whose failure tech.http.page-status reports. Skip on HTTP 429 or no answer.
tech.domains.multisite With two or more cultures, require an assigned non-wildcard domain for each culture. Use root cultures when available, otherwise configured languages. Skip a single culture.
tech.host.www Request the home page at the same host with www added or removed. Pass when it redirects to the main host or names another address in its canonical link. Not applicable to IP addresses, custom ports and hosts without a dot, and when the variant does not answer or shows no page.
tech.hreflang.present With two or more cultures require at least one alternate link with a hreflang attribute. Skip a single culture.
tech.hreflang.reciprocal Each declared alternate language link must resolve to HTTP(S), return a successful GET and have an alternate language link back to this page. No alternates means no reciprocity failure.
tech.http.page-status Open every audited page with GET. Fail on HTTP 400 or above, a redirect loop or a redirect from HTTPS to HTTP and show the redirects. Skip on HTTP 429. A network failure is an execution error. Other checks do not report the same failure again.
tech.http.redirect-chain Follow HEAD redirects with Location (301, 302, 303, 307 and 308). Fail above one hop. Stop on a repeated URL or after 50 hops. Not applicable to a loop or a redirect to HTTP that tech.http.page-status reports.
tech.http.soft-404 Request a random address that does not exist. Pass on HTTP 404 or 410. Fail on a successful answer, also after a redirect, and on HTTP 500 or above. Skip other answers.
tech.http.status-4xx Send HEAD requests to sitemap locations. Fail on the first status from 400 through 499, even if a browser GET succeeds. Audited pages are left to tech.http.page-status.
tech.http.status-5xx Send HEAD requests to sitemap locations. Fail on the first status from 500 through 599. Audited pages are left to tech.http.page-status.
tech.https.final Require a final HTTPS request URI after following HEAD redirects. This checks the scheme separately from the response status.
tech.https.mixed-content On HTTPS pages fail on an explicit http:// source in img, script or iframe, or href in link. Skip HTTP pages.
tech.links.depth List pages more than three clicks from the home page and linked pages that no path from it reaches. Links are collected as described in tech.links.orphans.
tech.links.inbound List pages that exactly one other page links to. Links are collected as described in tech.links.orphans.
tech.links.orphans List pages that no other page links to. Collected from the HTML of all audited pages at the end of a site audit. Scheme, letter case, trailing slash and fragment do not matter, and a link with parameters also counts for the page without them. Up to 500 other internal addresses without rel="nofollow", such as later pages of a list, are opened to read their links. Home pages, noindex pages and pages that do not open are not reported. Skip when the audit stopped at the page limit, the home page has no links in its HTML, or links remain unread and there would be a finding.
tech.meta-robots.follow Fail when a robots meta tag or an X-Robots-Tag response header contains nofollow or none. Links with rel="nofollow" belong to onpage.links.nofollow-internal.
tech.meta-robots.noindex Skip excluded paths. Fail on noindex or none in robots metadata or any X-Robots-Tag response header.
tech.robots.exists Require HTTP 200 from /robots.txt and a media type containing text.
tech.robots.sitemap-link Require a line starting with Sitemap: and containing http:// or https:// in robots.txt.
tech.robots.valid Ignore blank and comment lines. Each remaining trimmed line must start with User-agent, Disallow, Allow, Sitemap, Crawl-delay or Host followed by a colon and a value. Even an intentionally empty directive may be flagged.
tech.sitemap.consistency Each sitemap location must be an absolute URL outside excluded paths that Umbraco routes to published content in the routed culture with status below 400.
tech.sitemap.exists Require HTTP 200 from /sitemap.xml and a media type containing xml.
tech.sitemap.index-bloat Fail when more than 5% of sitemap URLs have noindex in HTML metadata. An empty set counts as zero. Response headers are checked separately on individual pages.
tech.sitemap.valid Require parseable XML with a sitemapindex root or a urlset root whose namespace contains sitemaps.org/schemas/sitemap. A DTD is rejected. Sitemap consumers follow same-host HTTP(S) child maps once each, up to 500 files, and record an error beyond that.
tech.url.trailing-slash Take the first three sitemap pages of this host without a file extension or a query. Request each with the trailing slash added or removed. Pass when the variant does not open, redirects or names the main address in its canonical link. Not applicable without a readable sitemap or suitable pages.
onpage.breadcrumbs Require a nav with aria-label="breadcrumb" or a BreadcrumbList type in JSON-LD.
onpage.charset Require a nonblank meta charset or a content-type http-equiv declaration specifying a charset within the first 1,024 response bytes.
onpage.description.exists Require nonempty trimmed content in meta name="description".
onpage.description.length Trim the description and count UTF-16 code units. Accept `DescriptionLengthMin` through `DescriptionLengthMax` inclusive (120–160 by default). Not applicable without a description.
onpage.description.unique Fail if another same-host sitemap page has the same trimmed description, ignoring case. Not applicable without a description.
onpage.h1.exists Require at least one H1 element. Empty text is tested separately.
onpage.h1.unique Fail on more than one H1 element. Not applicable without an H1, which onpage.h1.exists reports.
onpage.headings.empty Fail if any H1 through H6 has blank or whitespace-only text.
onpage.headings.hierarchy In document order, fail when the next heading is more than one level deeper, for example H2 followed by H4. Returning to a shallower level is allowed.
onpage.images.alt-empty Fail on an empty alt string unless role="presentation" or the image is in a header or footer. A missing attribute is evaluated separately.
onpage.images.alt-missing Fail on an absent alt attribute unless role="presentation". The header and footer exception applies only to explicitly empty alt text.
onpage.lang.attribute Compare the part before the first hyphen of HTML lang and the page culture, ignoring case. Use the site default when culture is blank. Skip if neither culture is available.
onpage.links.anchors Require trimmed internal anchor text of at least three characters. Reject click here, read more, here, this, link and more, ignoring case.
onpage.links.broken-external Not applicable unless `Scope.CheckExternalLinks` is on. Request links to other hosts with HEAD and confirm with GET, following redirects. Fail only on HTTP 404 or 410, or when the domain does not exist while another site answered. Sites often refuse automated requests, so HTTP 401, 403, 429, 5xx and no answer within 15 seconds are not findings. Skip when no site gave a clear answer. Private addresses are never requested.
onpage.links.broken-internal Probe same-host links and images with HEAD, excluding configured paths. Engine.MaxLinksPerPage (500) and MaxImagesPerPage (200) count distinct addresses after fragment removal. MaxLinkTargetsPerRun (50000) includes redirect destinations. MaxLinkRedirects (10) limits each chain. A confirmed loop is broken. Exhausting a budget leaves the address unverified. Confirm HTTP 400 or above with GET. Each address is requested once per run, and pages already read are not requested. HTTP 401 and 403 count as existing. Skip when some addresses did not answer, answered HTTP 429 or were left out due to time or target limits and no broken one was found. Links to audited pages that report their own failure are left out. Other hosts are never requested.
onpage.links.internal-count Require at least `MinInternalLinks` anchors (default 3) whose href resolves to the same host. Repeated destinations count separately.
onpage.links.nofollow-internal Fail on a same-host link with a nofollow rel token, ignoring case.
onpage.og.image Require a full http(s) address in og:image or og:image:url that opens with an image media type other than SVG. Only the headers are read. An image on another host is requested when `Scope.CheckExternalLinks` is on, otherwise the check is not applicable, as without the tag. Skip when there is no clear answer.
onpage.og.tags Require nonblank content for all three Open Graph properties og:title, og:description and og:image.
onpage.title.exists Require nonempty trimmed title text.
onpage.title.keyword-position Require the first whitespace-separated title token to occur in an H1 or meta description as a case-insensitive substring. Not applicable without a title, or when the page has neither an H1 nor a description.
onpage.title.length Trim title text and count UTF-16 code units. Accept `TitleLengthMin` through `TitleLengthMax` inclusive (50–60 by default). Not applicable without a title.
onpage.title.unique Fail when another same-host sitemap page has the same trimmed title, ignoring case. Distinct paths include query strings and ignore trailing slashes. Not applicable without a title.
onpage.twitter.tags Require meta names twitter:card, twitter:title and twitter:description. This rule checks presence only.
onpage.viewport Require viewport meta content containing width=device-width, ignoring case.
content.author.present Look for a nonblank author meta value, then JSON-LD author text or name, then visible text on an author link.
content.author.schema Require an Article, NewsArticle or BlogPosting author typed as Person or Organization, including a reference resolved by @id in the document.
content.chunkability Pass when the average trimmed paragraph length in the main region is at most 600 characters or a ul or ol exists there. No paragraphs gives an average of zero.
content.citations Skip below 500 words. Otherwise require at least one absolute HTTP(S) anchor to a different host.
content.duplicate Skip below five tokens. Compare sets of consecutive five-word windows of lowercased main text against other same-host sitemap pages. Fail if intersection size divided by union size exceeds 70%.
content.faq.block Require FAQPage markup, a question in a details summary or a section heading containing FAQ or Frequently asked questions. The question test uses the same English prefixes and question mark rule as question headings.
content.freshness Compare the later available publication or modification date with UTC now minus 12 calendar months. Older content fails. Skip if neither date can be parsed.
content.front-loading Require at least 20 trimmed characters in the first main paragraph and at least one digit, link with href or word shared with the title, ignoring case.
content.nap-consistency Fail on more than one distinct phone or address in body text including contact regions. Compare 10–15 digits after stripping punctuation, mapping an initial 8 to 7 for 11 digits. Recognize numbered English street addresses or text after Address:. Names do not affect this result.
content.published-date Require a parseable publication date. Prefer article:published_time, then JSON-LD datePublished, then time[datetime] marked published or pubdate, then the first unlabelled time. Dates are interpreted in UTC.
content.question-headings Skip below three headings across H1–H6. Otherwise require an H2, H3 or H4 ending in ? or starting with How, What, Why, When, Where or Who as a word, ignoring case.
content.thin Require at least `MinContentWords` (default 300). Count runs of letters or numbers at least two characters long in main, falling back to article then body. Omit nav, footer, aside, script and style. Other word-count gates use the same method.
content.updated-date Require a parseable modification date. Prefer article:modified_time, then JSON-LD dateModified, then time[datetime] with modified or updated in itemprop or class, then the second unlabelled time.
umbraco.content.seo-fields-empty Fail if any published node exposes a blank metaTitle or metaDescription, including any published culture for a variant field. This installation check uses these fixed aliases independently of editorial routing.
umbraco.cultures.domains-map Skip fewer than two cultures. Require domain coverage for each culture, including wildcard assignments in this lookup.
umbraco.doctype.no-template Fail when more than five published nodes have neither a published nor an assigned template. Ignore types listed in `ExcludeDocumentTypes`.
umbraco.exclude-paths.applied Each configured exclusion needs a published URL example and must be absent from crawler output. Even a correct exclusion can fail when no published example exists. Empty exclusions pass. Skip if published content is unavailable.
umbraco.media.alt-missing For each media type whose alias contains image, require a nonblank alt or umbracoAltText value. This inspects media properties independently of rendered image markup.
umbraco.media.unused CMS diagnostic without influence on the score. Fail when more than 20% of media items lack a reference by key, numeric ID or file path in edited or published content values. Verify template and external uses manually before removing anything.
umbraco.published-state.consistency For culture-varying content with at least one published variant, require publication in every configured language. Intentional partial translations can trigger this finding.
umbraco.templates.master-seo-blocks Inspect master templates and aliases containing master or layout. Require viewport and charset meta tags, nonblank title text and nonblank description content. Inspect rendered output separately for elements supplied by partial views.
""";
