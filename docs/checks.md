# SEO and GEO check catalog

[User guide](user-guide.md) · [Scoring and coverage](user-guide.md#scoring-and-coverage) · [Configuration](configuration.md) · [Provider setup](integrations.md)

Use the ID from a finding to locate its rule. Priority and resolution target apply only to failures. A confirmed field requires a document and evidence that the template uses its value. Developer means that someone should investigate the implementation. Editors may still own the underlying content.

Priority R marks a recommendation. It has no weight in the score. A document type's [audit profile](configuration.md#audit-profiles) can make a page check not applicable.

The scope below describes a full crawl. Page means each published document and language, Domain means each distinct origin, Root means each site and origin pair, and Installation runs once in a global crawl. Quick runs a subset of page checks. Complete includes domain and root checks except the three link graph checks, which require a full crawl. See [execution scopes](architecture.md#tree-traversal).

Limits are fixed unless a setting is named. HTML checks inspect the server response before JavaScript executes. A check can stop at its first finding. A passing heuristic cannot guarantee ranking, indexing, rich results or citation by a search engine.

| ID | Title | Category | Severity | AppliesTo | Priority | Resolution target |
|---|---|---|---|---|---|---|
| [`tech.canonical.conflict`](#techcanonicalconflict) | Canonical URL consistency | Technical | Critical | Both | P1 | Developer |
| [`tech.canonical.self`](#techcanonicalself) | Self-referencing canonical URL | Technical | Critical | Both | P1 | Developer |
| [`tech.canonical.target`](#techcanonicaltarget) | Canonical target | Technical | Critical | Both | P1 | Developer |
| [`tech.domains.multisite`](#techdomainsmultisite) | Culture domain assignments | Technical | Warning | Both | P2 | Developer |
| [`tech.host.www`](#techhostwww) | Address with and without www | Technical | Recommendation | Seo | R | Developer |
| [`tech.hreflang.present`](#techhreflangpresent) | Language alternates | Technical | Warning | Both | P2 | Developer |
| [`tech.hreflang.reciprocal`](#techhreflangreciprocal) | Reciprocal language alternates | Technical | Warning | Both | P2 | Developer |
| [`tech.http.page-status`](#techhttppage-status) | Page response | Technical | Critical | Both | P1 | Developer |
| [`tech.http.redirect-chain`](#techhttpredirect-chain) | Redirect chain length | Technical | Warning | Both | P2 | Developer |
| [`tech.http.soft-404`](#techhttpsoft-404) | Missing page status | Technical | Recommendation | Both | R | Developer |
| [`tech.http.status-4xx`](#techhttpstatus-4xx) | HTTP 4xx responses | Technical | Critical | Both | P1 | Developer |
| [`tech.http.status-5xx`](#techhttpstatus-5xx) | HTTP 5xx responses | Technical | Critical | Both | P1 | Developer |
| [`tech.https.final`](#techhttpsfinal) | Page served over HTTPS | Technical | Critical | Both | P1 | Developer |
| [`tech.https.mixed-content`](#techhttpsmixed-content) | HTTPS mixed content | Technical | Critical | Both | P1 | Developer |
| [`tech.links.depth`](#techlinksdepth) | Click depth | Technical | Recommendation | Both | R | Developer |
| [`tech.links.inbound`](#techlinksinbound) | Pages with a single internal link | Technical | Recommendation | Both | R | Developer |
| [`tech.links.orphans`](#techlinksorphans) | Pages without internal links | Technical | Recommendation | Both | R | Developer |
| [`tech.meta-robots.follow`](#techmeta-robotsfollow) | Page follow directive | Technical | Warning | Seo | P2 | Developer |
| [`tech.meta-robots.noindex`](#techmeta-robotsnoindex) | Public page indexability | Technical | Critical | Both | P1 | Developer |
| [`tech.robots.exists`](#techrobotsexists) | robots.txt accessibility | Technical | Critical | Both | P1 | Developer |
| [`tech.robots.sitemap-link`](#techrobotssitemap-link) | Sitemap directive in robots.txt | Technical | Warning | Both | P2 | Developer |
| [`tech.robots.valid`](#techrobotsvalid) | robots.txt syntax | Technical | Warning | Both | P2 | Developer |
| [`tech.sitemap.consistency`](#techsitemapconsistency) | Sitemap publication consistency | Technical | Warning | Both | P2 | Developer |
| [`tech.sitemap.exists`](#techsitemapexists) | sitemap.xml accessibility | Technical | Critical | Both | P1 | Developer |
| [`tech.sitemap.index-bloat`](#techsitemapindex-bloat) | Sitemap indexability | Technical | Warning | Seo | P2 | Developer |
| [`tech.sitemap.valid`](#techsitemapvalid) | Sitemap XML syntax | Technical | Warning | Both | P2 | Developer |
| [`tech.url.trailing-slash`](#techurltrailing-slash) | Trailing slash | Technical | Recommendation | Seo | R | Developer |
| [`onpage.breadcrumbs`](#onpagebreadcrumbs) | Breadcrumb navigation | OnPage | Warning | Both | P2 | Developer |
| [`onpage.charset`](#onpagecharset) | Early charset declaration | OnPage | Warning | Seo | P2 | Developer |
| [`onpage.description.exists`](#onpagedescriptionexists) | Meta description | OnPage | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.description.length`](#onpagedescriptionlength) | Description length | OnPage | Recommendation | Both | R | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.description.unique`](#onpagedescriptionunique) | Unique description | OnPage | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.h1.exists`](#onpageh1exists) | Main heading | OnPage | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.h1.unique`](#onpageh1unique) | Single H1 | OnPage | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.headings.empty`](#onpageheadingsempty) | Empty headings | OnPage | Info | Both | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.headings.hierarchy`](#onpageheadingshierarchy) | Heading hierarchy | OnPage | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.images.alt-empty`](#onpageimagesalt-empty) | Empty alternative text | OnPage | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.images.alt-missing`](#onpageimagesalt-missing) | Missing alternative text | OnPage | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.lang.attribute`](#onpagelangattribute) | Page language | OnPage | Critical | Both | P1 | Developer |
| [`onpage.links.anchors`](#onpagelinksanchors) | Descriptive internal links | OnPage | Info | Both | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.links.broken-external`](#onpagelinksbroken-external) | Broken external links | OnPage | Recommendation | Both | R | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.links.broken-internal`](#onpagelinksbroken-internal) | Broken internal links | OnPage | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.links.internal-count`](#onpagelinksinternal-count) | Internal link count | OnPage | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.links.nofollow-internal`](#onpagelinksnofollow-internal) | Internal nofollow links | OnPage | Warning | Seo | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.og.image`](#onpageogimage) | Open Graph image | OnPage | Recommendation | Seo | R | Developer |
| [`onpage.og.tags`](#onpageogtags) | Open Graph metadata | OnPage | Warning | Seo | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.title.exists`](#onpagetitleexists) | Page title | OnPage | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.title.keyword-position`](#onpagetitlekeyword-position) | Title keyword placement | OnPage | Info | Seo | P3 | Developer |
| [`onpage.title.length`](#onpagetitlelength) | Title length | OnPage | Recommendation | Both | R | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.title.unique`](#onpagetitleunique) | Unique title | OnPage | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`onpage.twitter.tags`](#onpagetwittertags) | Twitter Card metadata | OnPage | Info | Seo | P3 | Developer |
| [`onpage.viewport`](#onpageviewport) | Responsive viewport | OnPage | Critical | Seo | P1 | Developer |
| [`content.author.present`](#contentauthorpresent) | Author attribution | Content | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`content.author.schema`](#contentauthorschema) | Structured author attribution | Content | Info | Both | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`content.chunkability`](#contentchunkability) | Paragraph structure | Content | Info | Geo | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`content.citations`](#contentcitations) | External citations | Content | Info | Geo | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`content.duplicate`](#contentduplicate) | Duplicate content | Content | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`content.faq.block`](#contentfaqblock) | Frequently asked questions | Content | Recommendation | Geo | R | Umbraco UI if confirmed, otherwise Developer |
| [`content.freshness`](#contentfreshness) | Content freshness | Content | Info | Both | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`content.front-loading`](#contentfront-loading) | Opening paragraph | Content | Info | Geo | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`content.nap-consistency`](#contentnap-consistency) | Contact information consistency | Content | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`content.published-date`](#contentpublished-date) | Publication date | Content | Info | Both | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`content.question-headings`](#contentquestion-headings) | Question headings | Content | Recommendation | Geo | R | Umbraco UI if confirmed, otherwise Developer |
| [`content.thin`](#contentthin) | Content length | Content | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`content.updated-date`](#contentupdated-date) | Update date | Content | Info | Both | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.article`](#schemaarticle) | Article markup | Schema | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.breadcrumblist`](#schemabreadcrumblist) | BreadcrumbList markup | Schema | Warning | Both | P2 | Developer |
| [`schema.faqpage`](#schemafaqpage) | FAQ markup | Schema | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.generation.from-properties`](#schemagenerationfrom-properties) | Schema property values | Schema | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.jsonld.format`](#schemajsonldformat) | JSON-LD format | Schema | Info | Both | P3 | Developer |
| [`schema.localbusiness`](#schemalocalbusiness) | Local business markup | Schema | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.organization`](#schemaorganization) | Organization markup | Schema | Warning | Both | P2 | Developer |
| [`schema.product`](#schemaproduct) | Product markup | Schema | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.review`](#schemareview) | Review and rating fields | Schema | Warning | Seo | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.sameas`](#schemasameas) | Identity links | Schema | Info | Both | P3 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.validation.empty-fields`](#schemavalidationempty-fields) | Empty schema fields | Schema | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.validation.required-fields`](#schemavalidationrequired-fields) | Required schema fields | Schema | Critical | Both | P1 | Umbraco UI if confirmed, otherwise Developer |
| [`schema.website`](#schemawebsite) | WebSite markup | Schema | Warning | Both | P2 | Developer |
| [`perf.cls`](#perfcls) | Cumulative Layout Shift | Performance | Critical | Seo | P1 | Developer |
| [`perf.css.blocking`](#perfcssblocking) | Blocking stylesheets | Performance | Info | Seo | P3 | Developer |
| [`perf.dom-size`](#perfdom-size) | DOM size | Performance | Warning | Both | P2 | Developer |
| [`perf.fcp`](#perffcp) | First Contentful Paint | Performance | Warning | Seo | P2 | Developer |
| [`perf.images.dimensions`](#perfimagesdimensions) | Image dimensions | Performance | Warning | Seo | P2 | Developer |
| [`perf.images.lazy`](#perfimageslazy) | Lazy image loading | Performance | Info | Seo | P3 | Developer |
| [`perf.images.oversized`](#perfimagesoversized) | Image file size | Performance | Warning | Seo | P2 | Developer |
| [`perf.inp`](#perfinp) | Interaction to Next Paint | Performance | Critical | Seo | P1 | Developer |
| [`perf.js.blocking`](#perfjsblocking) | Blocking scripts | Performance | Warning | Seo | P2 | Developer |
| [`perf.lcp`](#perflcp) | Largest Contentful Paint | Performance | Critical | Seo | P1 | Developer |
| [`perf.no-js.content-accessible`](#perfno-jscontent-accessible) | Content without JavaScript | Performance | Critical | Both | P1 | Developer |
| [`perf.ttfb`](#perfttfb) | Time to First Byte | Performance | Warning | Seo | P2 | Developer |
| [`geo.ai-crawlers.allowed`](#geoai-crawlersallowed) | AI crawler access | Geo | Warning | Geo | P2 | Developer |
| [`geo.ai-visibility.gsc`](#geoai-visibilitygsc) | Generative search visibility | Geo | Info | Geo | P3 | Developer |
| [`geo.entity.linking`](#geoentitylinking) | Organization identity links | Geo | Info | Geo | P3 | Developer |
| [`geo.llms-txt.exists`](#geollms-txtexists) | llms.txt availability | Geo | Recommendation | Geo | R | Developer |
| [`geo.llms-txt.valid`](#geollms-txtvalid) | llms.txt structure | Geo | Recommendation | Geo | R | Developer |
| [`geo.nap.gbp`](#geonapgbp) | Business profile consistency | Geo | Warning | Both | P2 | Umbraco UI if confirmed, otherwise Developer |
| [`geo.quotes.data-backed`](#geoquotesdata-backed) | Supporting facts and quotations | Geo | Recommendation | Geo | R | Developer |
| [`geo.structured-summary`](#geostructured-summary) | Structured summary | Geo | Recommendation | Geo | R | Developer |
| [`geo.topic-depth`](#geotopic-depth) | Topic depth | Geo | Recommendation | Geo | R | Developer |
| [`umbraco.content.seo-fields-empty`](#umbracocontentseo-fields-empty) | Empty SEO properties | Umbraco | Warning | Both | P2 | Developer |
| [`umbraco.cultures.domains-map`](#umbracoculturesdomains-map) | Culture domain mapping | Umbraco | Critical | Both | P1 | Developer |
| [`umbraco.doctype.no-template`](#umbracodoctypeno-template) | Published pages without templates | Umbraco | Info | Both | P3 | Developer |
| [`umbraco.exclude-paths.applied`](#umbracoexclude-pathsapplied) | Excluded paths | Umbraco | Info | Both | P3 | Developer |
| [`umbraco.media.alt-missing`](#umbracomediaalt-missing) | Media alternative text | Umbraco | Warning | Both | P2 | Developer |
| [`umbraco.media.unused`](#umbracomediaunused) | Unused media | Umbraco | Recommendation | Both | R | Developer |
| [`umbraco.published-state.consistency`](#umbracopublished-stateconsistency) | Publication across cultures | Umbraco | Warning | Both | P2 | Developer |
| [`umbraco.templates.master-seo-blocks`](#umbracotemplatesmaster-seo-blocks) | Master template SEO blocks | Umbraco | Critical | Both | P1 | Developer |

## Technical (27)

### tech.canonical.conflict

**Canonical URL consistency** · Page · Technical · Critical · Both · P1 · Developer

Fail on multiple canonical links or when a valid canonical and any og:url resolve to different URLs relative to the page. The separate self check catches an absent canonical.

**Recommendation** — Keep one canonical link and use the same URL for og:url

### tech.canonical.self

**Self-referencing canonical URL** · Page · Technical · Critical · Both · P1 · Developer

Require exactly one nonblank canonical href. Resolve it against the page and compare scheme, host and path after trimming trailing slashes. Port, query and fragment do not participate. Not applicable when tech.canonical.target reports the same URL or tech.canonical.conflict reports repeated tags.

**Recommendation** — Set one canonical link to the public page URL

### tech.canonical.target

**Canonical target** · Page · Technical · Critical · Both · P1 · Developer

Take the single canonical URL on the same host. One equal to the final page URL passes without a request. Otherwise read it once per run without following redirects and fail on HTTP 400 or above, a redirect or noindex. Not applicable to a missing, repeated or external canonical and to an audited page whose failure tech.http.page-status reports. Skip on HTTP 429 or no answer.

**Recommendation** — Point the canonical link to a working, indexable page

### tech.domains.multisite

**Culture domain assignments** · Root · Technical · Warning · Both · P2 · Developer

With two or more cultures, require an assigned non-wildcard domain for each culture. Use root cultures when available, otherwise configured languages. Skip a single culture.

**Recommendation** — Assign a domain to each site culture in Umbraco

### tech.host.www

**Address with and without www** · Domain · Technical · Recommendation · Seo · R · Developer

Request the home page at the same host with www added or removed. Pass when it redirects to the main host or names another address in its canonical link. Not applicable to IP addresses, custom ports and hosts without a dot, and when the variant does not answer or shows no page.

**Recommendation** — Redirect the second host to the main one with HTTP 301

### tech.hreflang.present

**Language alternates** · Page · Technical · Warning · Both · P2 · Developer

With two or more cultures require at least one alternate link with a hreflang attribute. Skip a single culture.

**Recommendation** — Include alternate links with hreflang for translated pages

### tech.hreflang.reciprocal

**Reciprocal language alternates** · Page · Technical · Warning · Both · P2 · Developer

Each declared alternate language link must resolve to HTTP(S), return a successful GET and have an alternate language link back to this page. No alternates means no reciprocity failure.

**Recommendation** — Add a reverse hreflang link on the alternate page

### tech.http.page-status

**Page response** · Page · Technical · Critical · Both · P1 · Developer

Open every audited page with GET. Fail on HTTP 400 or above, a redirect loop or a redirect from HTTPS to HTTP and show the redirects. Skip on HTTP 429. A network failure is an execution error. Other checks do not report the same failure again.

**Recommendation** — Restore the page, correct its redirects or unpublish it

### tech.http.redirect-chain

**Redirect chain length** · Page · Technical · Warning · Both · P2 · Developer

Follow HEAD redirects with Location (301, 302, 303, 307 and 308). Fail above one hop. Stop on a repeated URL or after 50 hops. Not applicable to a loop or a redirect to HTTP that tech.http.page-status reports.

**Recommendation** — Redirect directly to the final URL

### tech.http.soft-404

**Missing page status** · Domain · Technical · Recommendation · Both · R · Developer

Request a random address that does not exist. Pass on HTTP 404 or 410. Fail on a successful answer, also after a redirect, and on HTTP 500 or above. Skip other answers.

**Recommendation** — Return HTTP 404 for missing pages instead of a normal page or a redirect

### tech.http.status-4xx

**HTTP 4xx responses** · Domain · Technical · Critical · Both · P1 · Developer

Send HEAD requests to sitemap locations. Fail on the first status from 400 through 499, even if a browser GET succeeds. Audited pages are left to tech.http.page-status.

**Recommendation** — Correct inaccessible URLs in the sitemap

### tech.http.status-5xx

**HTTP 5xx responses** · Domain · Technical · Critical · Both · P1 · Developer

Send HEAD requests to sitemap locations. Fail on the first status from 500 through 599. Audited pages are left to tech.http.page-status.

**Recommendation** — Resolve server errors for the affected URLs

### tech.https.final

**Page served over HTTPS** · Page · Technical · Critical · Both · P1 · Developer

Require a final HTTPS request URI after following HEAD redirects. This checks the scheme separately from the response status.

**Recommendation** — Configure HTTPS redirect in web.config or reverse proxy

### tech.https.mixed-content

**HTTPS mixed content** · Page · Technical · Critical · Both · P1 · Developer

On HTTPS pages fail on an explicit http:// source in img, script or iframe, or href in link. Skip HTTP pages.

**Recommendation** — Load all resources over HTTPS

### tech.links.depth

**Click depth** · Root · Technical · Recommendation · Both · R · Developer

List pages more than three clicks from the home page and linked pages that no path from it reaches. Links are collected as described in tech.links.orphans.

**Recommendation** — Link to the listed pages from a page closer to the home page

### tech.links.inbound

**Pages with a single internal link** · Root · Technical · Recommendation · Both · R · Developer

List pages that exactly one other page links to. Links are collected as described in tech.links.orphans.

**Recommendation** — Add links to important pages of the list from related pages

### tech.links.orphans

**Pages without internal links** · Root · Technical · Recommendation · Both · R · Developer

List pages that no other page links to. Collected from the HTML of all audited pages at the end of a site audit. Scheme, letter case, trailing slash and fragment do not matter, and a link with parameters also counts for the page without them. Up to 500 other internal addresses without rel="nofollow", such as later pages of a list, are opened to read their links. Home pages, noindex pages and pages that do not open are not reported. Skip when the audit stopped at the page limit, the home page has no links in its HTML, or links remain unread and there would be a finding.

**Recommendation** — Link to the listed pages from a related page or a menu

### tech.meta-robots.follow

**Page follow directive** · Page · Technical · Warning · Seo · P2 · Developer

Fail when a robots meta tag or an X-Robots-Tag response header contains nofollow or none. Links with rel="nofollow" belong to onpage.links.nofollow-internal.

**Recommendation** — Remove nofollow from pages whose links crawlers should follow

### tech.meta-robots.noindex

**Public page indexability** · Page · Technical · Critical · Both · P1 · Developer

Skip excluded paths. Fail on noindex or none in robots metadata or any X-Robots-Tag response header.

**Recommendation** — Remove noindex directives from pages intended for indexing

### tech.robots.exists

**robots.txt accessibility** · Domain · Technical · Critical · Both · P1 · Developer

Require HTTP 200 from /robots.txt and a media type containing text.

**Recommendation** — Serve /robots.txt with the correct MIME type

### tech.robots.sitemap-link

**Sitemap directive in robots.txt** · Domain · Technical · Warning · Both · P2 · Developer

Require a line starting with Sitemap: and containing http:// or https:// in robots.txt.

**Recommendation** — Add a Sitemap directive with an absolute HTTP or HTTPS URL

### tech.robots.valid

**robots.txt syntax** · Domain · Technical · Warning · Both · P2 · Developer

Ignore blank and comment lines. Each remaining trimmed line must start with User-agent, Disallow, Allow, Sitemap, Crawl-delay or Host followed by a colon and a value. Even an intentionally empty directive may be flagged.

**Recommendation** — Correct the first invalid directive and provide a value

### tech.sitemap.consistency

**Sitemap publication consistency** · Domain · Technical · Warning · Both · P2 · Developer

Each sitemap location must be an absolute URL outside excluded paths that Umbraco routes to published content in the routed culture with status below 400.

**Recommendation** — Remove excluded or unpublished pages from the sitemap

### tech.sitemap.exists

**sitemap.xml accessibility** · Domain · Technical · Critical · Both · P1 · Developer

Require HTTP 200 from /sitemap.xml and a media type containing xml.

**Recommendation** — Serve /sitemap.xml with the correct MIME type

### tech.sitemap.index-bloat

**Sitemap indexability** · Domain · Technical · Warning · Seo · P2 · Developer

Fail when more than 5% of sitemap URLs have noindex in HTML metadata. An empty set counts as zero. Response headers are checked separately on individual pages.

**Recommendation** — Remove noindex pages from the sitemap or allow indexing

### tech.sitemap.valid

**Sitemap XML syntax** · Domain · Technical · Warning · Both · P2 · Developer

Require parseable XML with a sitemapindex root or a urlset root whose namespace contains sitemaps.org/schemas/sitemap. A DTD is rejected. Sitemap consumers follow same-host HTTP(S) child maps once each, up to 500 files, and record an error beyond that.

**Recommendation** — Use a sitemapindex or a urlset with the standard sitemap namespace

### tech.url.trailing-slash

**Trailing slash** · Domain · Technical · Recommendation · Seo · R · Developer

Take the first three sitemap pages of this host without a file extension or a query. Request each with the trailing slash added or removed. Pass when the variant does not open, redirects or names the main address in its canonical link. Not applicable without a readable sitemap or suitable pages.

**Recommendation** — Redirect one form to the other or name the main address in the canonical link

## OnPage (25)

### onpage.breadcrumbs

**Breadcrumb navigation** · Page · OnPage · Warning · Both · P2 · Developer

Require a nav with aria-label="breadcrumb" or a BreadcrumbList type in JSON-LD.

**Recommendation** — Provide a labelled breadcrumb navigation element or BreadcrumbList structured data

### onpage.charset

**Early charset declaration** · Page · OnPage · Warning · Seo · P2 · Developer

Require a nonblank meta charset or a content-type http-equiv declaration specifying a charset within the first 1,024 response bytes.

**Recommendation** — Place a charset meta tag at the start of the document head

### onpage.description.exists

**Meta description** · Page · OnPage · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Require nonempty trimmed content in meta name="description".

**Recommendation** — Write a short summary of the page in the description meta tag

### onpage.description.length

**Description length** · Page · OnPage · Recommendation · Both · R · Umbraco UI if confirmed, otherwise Developer

Trim the description and count UTF-16 code units. Accept `DescriptionLengthMin` through `DescriptionLengthMax` inclusive (120–160 by default). Not applicable without a description.

**Recommendation** — Edit the description to fit the 120–160 character range

### onpage.description.unique

**Unique description** · Page · OnPage · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Fail if another same-host sitemap page has the same trimmed description, ignoring case. Not applicable without a description.

**Recommendation** — Give each page a distinct summary

### onpage.h1.exists

**Main heading** · Page · OnPage · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Require at least one H1 element. Empty text is tested separately.

**Recommendation** — Add an H1 containing the main page heading

### onpage.h1.unique

**Single H1** · Page · OnPage · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Fail on more than one H1 element. Not applicable without an H1, which onpage.h1.exists reports.

**Recommendation** — Use one H1 and lower levels for subsections

### onpage.headings.empty

**Empty headings** · Page · OnPage · Info · Both · P3 · Umbraco UI if confirmed, otherwise Developer

Fail if any H1 through H6 has blank or whitespace-only text.

**Recommendation** — Add heading text or remove empty heading elements

### onpage.headings.hierarchy

**Heading hierarchy** · Page · OnPage · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

In document order, fail when the next heading is more than one level deeper, for example H2 followed by H4. Returning to a shallower level is allowed.

**Recommendation** — Increase heading depth one level at a time

### onpage.images.alt-empty

**Empty alternative text** · Page · OnPage · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Fail on an empty alt string unless role="presentation" or the image is in a header or footer. A missing attribute is evaluated separately.

**Recommendation** — Describe the image in its alt attribute

### onpage.images.alt-missing

**Missing alternative text** · Page · OnPage · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Fail on an absent alt attribute unless role="presentation". The header and footer exception applies only to explicitly empty alt text.

**Recommendation** — Describe the image in its alt attribute

### onpage.lang.attribute

**Page language** · Page · OnPage · Critical · Both · P1 · Developer

Compare the part before the first hyphen of HTML lang and the page culture, ignoring case. Use the site default when culture is blank. Skip if neither culture is available.

**Recommendation** — Set the html lang attribute to the page language

### onpage.links.anchors

**Descriptive internal links** · Page · OnPage · Info · Both · P3 · Umbraco UI if confirmed, otherwise Developer

Require trimmed internal anchor text of at least three characters. Reject click here, read more, here, this, link and more, ignoring case.

**Recommendation** — Use specific anchor text describing the destination

### onpage.links.broken-external

**Broken external links** · Page · OnPage · Recommendation · Both · R · Umbraco UI if confirmed, otherwise Developer

Not applicable unless `Scope.CheckExternalLinks` is on. Request links to other hosts with HEAD and confirm with GET, following redirects. Fail only on HTTP 404 or 410, or when the domain does not exist while another site answered. Sites often refuse automated requests, so HTTP 401, 403, 429, 5xx and no answer within 15 seconds are not findings. Skip when no site gave a clear answer. Private addresses are never requested.

**Recommendation** — Correct or remove the listed addresses

### onpage.links.broken-internal

**Broken internal links** · Page · OnPage · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Probe same-host links and images with HEAD, excluding configured paths. Engine.MaxLinksPerPage (500) and MaxImagesPerPage (200) count distinct addresses after fragment removal. MaxLinkTargetsPerRun (50000) includes redirect destinations. MaxLinkRedirects (10) limits each chain. A confirmed loop is broken. Exhausting a budget leaves the address unverified. Confirm HTTP 400 or above with GET. Each address is requested once per run, and pages already read are not requested. HTTP 401 and 403 count as existing. Skip when some addresses did not answer, answered HTTP 429 or were left out due to time or target limits and no broken one was found. Links to audited pages that report their own failure are left out. Other hosts are never requested.

**Recommendation** — Correct or remove the listed addresses

### onpage.links.internal-count

**Internal link count** · Page · OnPage · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Require at least `MinInternalLinks` anchors (default 3) whose href resolves to the same host. Repeated destinations count separately.

**Recommendation** — Link to at least three relevant internal resources

### onpage.links.nofollow-internal

**Internal nofollow links** · Page · OnPage · Warning · Seo · P2 · Umbraco UI if confirmed, otherwise Developer

Fail on a same-host link with a nofollow rel token, ignoring case.

**Recommendation** — Remove nofollow from internal links

### onpage.og.image

**Open Graph image** · Page · OnPage · Recommendation · Seo · R · Developer

Require a full http(s) address in og:image or og:image:url that opens with an image media type other than SVG. Only the headers are read. An image on another host is requested when `Scope.CheckExternalLinks` is on, otherwise the check is not applicable, as without the tag. Skip when there is no clear answer.

**Recommendation** — Use the full address of an existing JPEG, PNG or WebP image

### onpage.og.tags

**Open Graph metadata** · Page · OnPage · Warning · Seo · P2 · Umbraco UI if confirmed, otherwise Developer

Require nonblank content for all three Open Graph properties og:title, og:description and og:image.

**Recommendation** — Populate the missing Open Graph properties

### onpage.title.exists

**Page title** · Page · OnPage · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Require nonempty trimmed title text.

**Recommendation** — Add a descriptive title to the page head

### onpage.title.keyword-position

**Title keyword placement** · Page · OnPage · Info · Seo · P3 · Developer

Require the first whitespace-separated title token to occur in an H1 or meta description as a case-insensitive substring. Not applicable without a title, or when the page has neither an H1 nor a description.

**Recommendation** — Include the main title keyword naturally in the description or H1

### onpage.title.length

**Title length** · Page · OnPage · Recommendation · Both · R · Umbraco UI if confirmed, otherwise Developer

Trim title text and count UTF-16 code units. Accept `TitleLengthMin` through `TitleLengthMax` inclusive (50–60 by default). Not applicable without a title.

**Recommendation** — Edit the title to fit the 50–60 character range

### onpage.title.unique

**Unique title** · Page · OnPage · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Fail when another same-host sitemap page has the same trimmed title, ignoring case. Distinct paths include query strings and ignore trailing slashes. Not applicable without a title.

**Recommendation** — Write a distinct title for each page

### onpage.twitter.tags

**Twitter Card metadata** · Page · OnPage · Info · Seo · P3 · Developer

Require meta names twitter:card, twitter:title and twitter:description. This rule checks presence only.

**Recommendation** — Add the missing Twitter Card meta tags

### onpage.viewport

**Responsive viewport** · Page · OnPage · Critical · Seo · P1 · Developer

Require viewport meta content containing width=device-width, ignoring case.

**Recommendation** — Set the viewport width to device-width

## Content (13)

### content.author.present

**Author attribution** · Page · Content · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Look for a nonblank author meta value, then JSON-LD author text or name, then visible text on an author link.

**Recommendation** — Identify the author in metadata or an author link

### content.author.schema

**Structured author attribution** · Page · Content · Info · Both · P3 · Umbraco UI if confirmed, otherwise Developer

Require an Article, NewsArticle or BlogPosting author typed as Person or Organization, including a reference resolved by @id in the document.

**Recommendation** — Link the article author to a Person or Organization node

### content.chunkability

**Paragraph structure** · Page · Content · Info · Geo · P3 · Umbraco UI if confirmed, otherwise Developer

Pass when the average trimmed paragraph length in the main region is at most 600 characters or a ul or ol exists there. No paragraphs gives an average of zero.

**Recommendation** — Split long paragraphs or organize related items into lists

### content.citations

**External citations** · Page · Content · Info · Geo · P3 · Umbraco UI if confirmed, otherwise Developer

Skip below 500 words. Otherwise require at least one absolute HTTP(S) anchor to a different host.

**Recommendation** — Link to relevant external sources

### content.duplicate

**Duplicate content** · Page · Content · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Skip below five tokens. Compare sets of consecutive five-word windows of lowercased main text against other same-host sitemap pages. Fail if intersection size divided by union size exceeds 70%.

**Recommendation** — Consolidate overlapping pages or provide distinct content

### content.faq.block

**Frequently asked questions** · Page · Content · Recommendation · Geo · R · Umbraco UI if confirmed, otherwise Developer

Require FAQPage markup, a question in a details summary or a section heading containing FAQ or Frequently asked questions. The question test uses the same English prefixes and question mark rule as question headings.

**Recommendation** — Add an FAQ section with relevant questions and answers

### content.freshness

**Content freshness** · Page · Content · Info · Both · P3 · Umbraco UI if confirmed, otherwise Developer

Compare the later available publication or modification date with UTC now minus 12 calendar months. Older content fails. Skip if neither date can be parsed.

**Recommendation** — Review outdated information and record the revision date

### content.front-loading

**Opening paragraph** · Page · Content · Info · Geo · P3 · Umbraco UI if confirmed, otherwise Developer

Require at least 20 trimmed characters in the first main paragraph and at least one digit, link with href or word shared with the title, ignoring case.

**Recommendation** — Start with at least 20 characters including a title term, number or link

### content.nap-consistency

**Contact information consistency** · Page · Content · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Fail on more than one distinct phone or address in body text including contact regions. Compare 10–15 digits after stripping punctuation, mapping an initial 8 to 7 for 11 digits. Recognize numbered English street addresses or text after Address:. Names do not affect this result.

**Recommendation** — Use consistent contact information throughout the page

### content.published-date

**Publication date** · Page · Content · Info · Both · P3 · Umbraco UI if confirmed, otherwise Developer

Require a parseable publication date. Prefer article:published_time, then JSON-LD datePublished, then time[datetime] marked published or pubdate, then the first unlabelled time. Dates are interpreted in UTC.

**Recommendation** — Provide the datePublished property in article metadata

### content.question-headings

**Question headings** · Page · Content · Recommendation · Geo · R · Umbraco UI if confirmed, otherwise Developer

Skip below three headings across H1–H6. Otherwise require an H2, H3 or H4 ending in ? or starting with How, What, Why, When, Where or Who as a word, ignoring case.

**Recommendation** — Phrase a relevant H2, H3 or H4 as a reader question

### content.thin

**Content length** · Page · Content · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Require at least `MinContentWords` (default 300). Count runs of letters or numbers at least two characters long in main, falling back to article then body. Omit nav, footer, aside, script and style. Other word-count gates use the same method.

**Recommendation** — Expand the main text with useful detail

### content.updated-date

**Update date** · Page · Content · Info · Both · P3 · Umbraco UI if confirmed, otherwise Developer

Require a parseable modification date. Prefer article:modified_time, then JSON-LD dateModified, then time[datetime] with modified or updated in itemprop or class, then the second unlabelled time.

**Recommendation** — Provide the dateModified property in article metadata

## Schema (13)

### schema.article

**Article markup** · Page · Schema · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Require Article or BlogPosting for the article profile or when the document type alias contains article, blog or post, or a property is named author. Skip other pages.

**Recommendation** — Add an Article or BlogPosting node

### schema.breadcrumblist

**BreadcrumbList markup** · Page · Schema · Warning · Both · P2 · Developer

Require a BreadcrumbList node. Visible HTML breadcrumbs alone satisfy only the separate on-page alternative.

**Recommendation** — Add BreadcrumbList structured data

### schema.faqpage

**FAQ markup** · Page · Schema · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Require FAQPage for a question in a details summary, a section heading containing FAQ or Frequently asked questions, a .faq or #faq element, an itemtype ending in FAQPage, or existing FAQ schema. Skip when no signal is present.

**Recommendation** — Describe the visible questions and answers in a FAQPage node

### schema.generation.from-properties

**Schema property values** · Page · Schema · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Fail on a literal `{{` in a JSON-LD block or a string value exactly equal to a CMS property alias. This detects possible unexpanded placeholders but cannot prove how the view was written.

**Recommendation** — Render actual property values in structured data

### schema.jsonld.format

**JSON-LD format** · Page · Schema · Info · Both · P3 · Developer

Require at least one script with the application/ld+json media type. Presence alone passes this test. Only parsed blocks contribute typed nodes to the other schema tests. Arrays, nested objects, @graph and multiple @type values are supported.

**Recommendation** — Publish structured data in a JSON-LD script

### schema.localbusiness

**Local business markup** · Page · Schema · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Require LocalBusiness if the type alias includes contact, location or branch, a phone or address is detected, a property is named phone, telephone or address, or markup contains an address element, tel link or telephone/address itemprop. Otherwise skip.

**Recommendation** — Add LocalBusiness markup with name, address and telephone

### schema.organization

**Organization markup** · Root · Schema · Warning · Both · P2 · Developer

Require an Organization node in the JSON-LD of one page per site and origin: the first page of the crawl, normally the home page.

**Recommendation** — Add Organization structured data

### schema.product

**Product markup** · Page · Schema · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Require Product for the product profile, a type alias containing product, a price property, or HTML with price itemprop, data-price, .price or product:price:amount metadata. Otherwise skip.

**Recommendation** — Add Product markup with name and offers

### schema.review

**Review and rating fields** · Page · Schema · Warning · Seo · P2 · Umbraco UI if confirmed, otherwise Developer

Each Review needs author and reviewRating. Each AggregateRating needs ratingValue and reviewCount. Missing or empty values fail. Absence of both types passes.

**Recommendation** — Supply the missing author, rating or review count

### schema.sameas

**Identity links** · Page · Schema · Info · Both · P3 · Umbraco UI if confirmed, otherwise Developer

Require a sameAs array on at least one typed node with an absolute HTTP or HTTPS URL. A single scalar URL does not satisfy this rule.

**Recommendation** — Add a sameAs array with a verified profile URL

### schema.validation.empty-fields

**Empty schema fields** · Page · Schema · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Fail if a property on any typed node is null, a blank string, an empty array or an empty object. Zero and false are valid here.

**Recommendation** — Populate empty values or omit optional fields

### schema.validation.required-fields

**Required schema fields** · Page · Schema · Critical · Both · P1 · Umbraco UI if confirmed, otherwise Developer

Check property presence by exact name. Organization and WebSite need name and url. BreadcrumbList needs itemListElement. Article and BlogPosting need headline, author and datePublished. Product needs name and offers. FAQPage needs mainEntity. LocalBusiness needs name, address and telephone. Review needs author and reviewRating. AggregateRating needs ratingValue and reviewCount. Other types have no required list.

**Recommendation** — Supply the listed properties

### schema.website

**WebSite markup** · Root · Schema · Warning · Both · P2 · Developer

Require a WebSite node in the JSON-LD of one page per site and origin: the first page of the crawl, normally the home page.

**Recommendation** — Add WebSite structured data

## Performance (12)

### perf.cls

**Cumulative Layout Shift** · Page · Performance · Critical · Seo · P1 · Developer

Cumulative Layout Shift measures visual movement. Pass at or below 0.1 (unitless). Skip if PageSpeed cannot supply this metric.

**Recommendation** — Reserve space for images, embeds and dynamically inserted content

### perf.css.blocking

**Blocking stylesheets** · Page · Performance · Info · Seo · P3 · Developer

Fail when the head contains more than three stylesheet links and none has a media attribute.

**Recommendation** — Consolidate stylesheets and use media attributes for conditional styles

### perf.dom-size

**DOM size** · Page · Performance · Warning · Both · P2 · Developer

Count all elements in the parsed document. Pass at or below `MaxDomSize` (1,500 by default).

**Recommendation** — Simplify deeply nested markup and render fewer elements

### perf.fcp

**First Contentful Paint** · Page · Performance · Warning · Seo · P2 · Developer

First Contentful Paint measures time to the first visible content. Pass at or below 1.8 seconds. Skip if unavailable from PageSpeed.

**Recommendation** — Inline critical styles and defer nonessential scripts

### perf.images.dimensions

**Image dimensions** · Page · Performance · Warning · Seo · P2 · Developer

Every image needs both width and height attributes or a nonempty inline aspect-ratio declaration. External stylesheets are not evaluated.

**Recommendation** — Set both width and height attributes or declare an inline aspect-ratio

### perf.images.lazy

**Lazy image loading** · Page · Performance · Info · Seo · P3 · Developer

Require loading="lazy" from the fourth image onward and on every footer image, including images among the first three. Document order approximates visibility.

**Recommendation** — Set loading to lazy on these images

### perf.images.oversized

**Image file size** · Page · Performance · Warning · Seo · P2 · Developer

Use HEAD Content-Length for HTTP(S) image sources. Ignore missing lengths and error responses. Fail above `MaxImageSizeKb` (200 by default, 1 KB = 1,024 bytes). Paths other than .webp and .avif also fail above 100 KB, even with a higher configured limit.

**Recommendation** — Compress large images and serve WebP or AVIF where possible

### perf.inp

**Interaction to Next Paint** · Page · Performance · Critical · Seo · P1 · Developer

Interaction to Next Paint measures responsiveness. Pass at or below 200 milliseconds. Skip if unavailable from PageSpeed.

**Recommendation** — Break up long tasks and reduce work in event handlers

### perf.js.blocking

**Blocking scripts** · Page · Performance · Warning · Seo · P2 · Developer

Fail on an external script in the head unless it has defer, async or type="module".

**Recommendation** — Use defer, async or module scripts where appropriate

### perf.lcp

**Largest Contentful Paint** · Page · Performance · Critical · Seo · P1 · Developer

Largest Contentful Paint measures when the largest content element renders. Pass at or below 2.5 seconds. Skip if unavailable from PageSpeed.

**Recommendation** — Prioritize the largest visible image and reduce render-blocking resources

### perf.no-js.content-accessible

**Content without JavaScript** · Page · Performance · Critical · Both · P1 · Developer

Remove script and noscript. Fail below 200 main-text characters when an application mount exists (`#app`, `#root`, `#__next`, `#__nuxt`, `#svelte`, app-root, ng-app, data-reactroot or data-v-app).

**Recommendation** — Render the main content on the server or pre-render the page

### perf.ttfb

**Time to First Byte** · Page · Performance · Warning · Seo · P2 · Developer

Time to First Byte measures the wait for the first response byte. Pass at or below 0.8 seconds. Skip if unavailable from PageSpeed.

**Recommendation** — Cache page responses and reduce server processing time

## Geo (9)

### geo.ai-crawlers.allowed

**AI crawler access** · Domain · Geo · Warning · Geo · P2 · Developer

Fail on a root Disallow rule for * or any of GPTBot, ClaudeBot, PerplexityBot, Google-Extended, CCBot and Bytespider. This reads robots.txt locally without querying an AI provider.

**Recommendation** — Review crawler-specific and global robots.txt rules

### geo.ai-visibility.gsc

**Generative search visibility** · Domain · Geo · Info · Geo · P3 · Developer

Pass if Search Console reports positive brand mentions or impressions. Zero for both fails. Disabled integration or an unavailable generative report skips. A request failure can yield Error. Daily web analytics are independent.

**Recommendation** — Review search visibility and indexing for the site

### geo.entity.linking

**Organization identity links** · Page · Geo · Info · Geo · P3 · Developer

Require at least two distinct absolute HTTP(S) Organization sameAs URLs, scalar or array, on these hosts or their subdomains — wikipedia.org, wikidata.org, crunchbase.com, linkedin.com, bloomberg.com, facebook.com, instagram.com, youtube.com, twitter.com, x.com, tiktok.com, threads.net, vk.com, t.me, pinterest.com or github.com.

**Recommendation** — Link to at least two official profiles using Organization.sameAs

### geo.llms-txt.exists

**llms.txt availability** · Domain · Geo · Recommendation · Geo · R · Developer

Require HTTP 200 from /llms.txt at the site origin.

**Recommendation** — Publish llms.txt at the site root

### geo.llms-txt.valid

**llms.txt structure** · Domain · Geo · Recommendation · Geo · R · Developer

Skip unless /llms.txt returns 200. Require at least one Markdown link under a level 1–6 heading. Each parsed link must be HTTP(S) or root-relative with a single leading slash and no backslash.

**Recommendation** — Use Markdown headings and absolute or root-relative links

### geo.nap.gbp

**Business profile consistency** · Page · Geo · Warning · Both · P2 · Umbraco UI if confirmed, otherwise Developer

Compare the first LocalBusiness with the mapped Business Profile. Compare name and address as uppercase letters and digits, phone as digits only. Join streetAddress, addressLocality, addressRegion, postalCode and addressCountry in that order. Skip when disabled, unmapped, assigned to another site or missing schema or profile.

**Recommendation** — Align the business profile and structured contact details

### geo.quotes.data-backed

**Supporting facts and quotations** · Page · Geo · Recommendation · Geo · R · Developer

Skip below 500 words. Require at least three numeric occurrences in main text or a blockquote or cite element. The test does not verify the accuracy of claims.

**Recommendation** — Support key claims with figures, quotations or citations

### geo.structured-summary

**Structured summary** · Page · Geo · Recommendation · Geo · R · Developer

Skip at 1,000 words or fewer. Longer pages need an aside, or a section or div with class summary, tldr or key-points.

**Recommendation** — Add a concise summary or key points section

### geo.topic-depth

**Topic depth** · Page · Geo · Recommendation · Geo · R · Developer

Require three other sitemap paths each sharing at least two distinct title words of two or more characters with this title. Comparison ignores case. A title with fewer than two keywords fails. Not applicable without a title.

**Recommendation** — Develop at least three related pages with descriptive titles

## Umbraco (8)

### umbraco.content.seo-fields-empty

**Empty SEO properties** · Installation · Umbraco · Warning · Both · P2 · Developer

Fail if any published node exposes a blank metaTitle or metaDescription, including any published culture for a variant field. This installation check uses these fixed aliases independently of editorial routing.

**Recommendation** — Populate the metaTitle and metaDescription fields and publish the changes

### umbraco.cultures.domains-map

**Culture domain mapping** · Root · Umbraco · Critical · Both · P1 · Developer

Skip fewer than two cultures. Require domain coverage for each culture, including wildcard assignments in this lookup.

**Recommendation** — Assign a domain to each site culture

### umbraco.doctype.no-template

**Published pages without templates** · Installation · Umbraco · Info · Both · P3 · Developer

Fail when more than five published nodes have neither a published nor an assigned template. Ignore types listed in `ExcludeDocumentTypes`.

**Recommendation** — Assign a template or exclude intentionally headless document types

### umbraco.exclude-paths.applied

**Excluded paths** · Installation · Umbraco · Info · Both · P3 · Developer

Each configured exclusion needs a published URL example and must be absent from crawler output. Even a correct exclusion can fail when no published example exists. Empty exclusions pass. Skip if published content is unavailable.

**Recommendation** — Check the configured paths against published URLs and crawler scope

### umbraco.media.alt-missing

**Media alternative text** · Installation · Umbraco · Warning · Both · P2 · Developer

For each media type whose alias contains image, require a nonblank alt or umbracoAltText value. This inspects media properties independently of rendered image markup.

**Recommendation** — Fill the alt or umbracoAltText property for the image

### umbraco.media.unused

**Unused media** · Installation · Umbraco · Recommendation · Both · R · Developer

CMS diagnostic without influence on the score. Fail when more than 20% of media items lack a reference by key, numeric ID or file path in edited or published content values. Verify template and external uses manually before removing anything.

**Recommendation** — Review unreferenced media before removing files

### umbraco.published-state.consistency

**Publication across cultures** · Installation · Umbraco · Warning · Both · P2 · Developer

For culture-varying content with at least one published variant, require publication in every configured language. Intentional partial translations can trigger this finding.

**Recommendation** — Publish the missing language variants

### umbraco.templates.master-seo-blocks

**Master template SEO blocks** · Installation · Umbraco · Critical · Both · P1 · Developer

Inspect master templates and aliases containing master or layout. Require viewport and charset meta tags, nonblank title text and nonblank description content. Inspect rendered output separately for elements supplied by partial views.

**Recommendation** — Add the missing metadata block to the shared layout
