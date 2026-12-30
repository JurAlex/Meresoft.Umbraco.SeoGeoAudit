# Architecture

[Installation and configuration](../README.md) · [API reference](api.md)

## C4 L1 — System context

```mermaid
flowchart LR
    Editor["Editor"] -->|Page audit| System["Umbraco 17 with SEO GEO Audit"]
    Admin["Administrator"] -->|Audits and settings| System
    System -->|GET and HEAD| Site["Public website, robots.txt, sitemap.xml"]
    System -->|OAuth and metrics| Google["Google Search Console and PageSpeed"]
    System -.->|Business profile client| GBP["Google Business Profile"]
```

Enable integrations individually. Network checks require access to the public site.

## C4 L2 — Containers

```mermaid
flowchart TB
    Browser["Browser · Lit and backoffice"]
    subgraph App["Umbraco application"]
        Web["ASP.NET Core / .NET 10 · REST, audit service, scheduler"]
        Cms["Umbraco content services and published cache"]
    end
    Browser -->|HTTPS and backoffice token| Web
    Web -->|DI| Cms
    Web -->|EF Core| DB[("SQL Server · umbracoDbDSN")]
    Cms --> DB

    Web -->|HttpClient| Remote["Site and external APIs"]
```

`SeoGeoAuditComposer` registers services, checks, HTTP clients, storage, migrations and the scheduler. `SectionEntryPoint` registers the manifest, permission policies and saved settings. The scheduler uses UTC and a shared database lease to coordinate instances.

`AuditDatabase` reads the connection string and provider when they are needed, so a database chosen in the Umbraco installer works without a restart. Background work waits until the migrations finish. With a provider other than SQL Server no tables are created, background work stays off and the API answers 503 with the reason.

## Data flow

```mermaid
sequenceDiagram
    participant UI as Backoffice
    participant API as RunsController
    participant S as SeoGeoAuditService
    participant R as AuditRunner
    participant DB as SQL Server
    UI->>API: POST /runs
    API->>S: RunAsync in a separate DI scope
    S->>R: AuditOptions
    R->>DB: Create a Running record
    API-->>UI: 202 and runId after first save
    R->>R: Select checks and bound concurrency
    R->>DB: Write batches of up to 500 results
    R->>DB: Update counts, score and status
    UI->>API: GET /runs/{id}
    API->>DB: Load summary
    API-->>UI: Run summary
    UI->>API: GET /runs/{id}/results
    API-->>UI: Results page
```

The state of one run (progress and site scores) lives in the scoped `RunState`. `AuditDbContext` holds only stored data.

`AuditCheckBase` measures duration and converts ordinary exceptions to `Error`. Individual timeouts also give `Error`. On a run failure, the engine attempts to persist `Failed`.

## Health and coverage

Version 4 retains the version 3 weights: Critical at 10, Warning at 3, Info at 1 and Recommendation at 0. Health equals 100 times passed weight divided by combined passed and failed weight. Coverage equals 100 × (Passed + Failed) / (Passed + Failed + Skipped + Errors). `NotApplicable` and `Ignored` rows are stored but left out of the score, coverage and totals. Skips and errors reduce coverage. Both percentages round to two decimals with midpoint ties going to even. For 75 passes, 5 failures and 20 skips of equal weight, health is 93.75% and coverage is 80%.

With no passes or failures the database stores zero and `hasScore=false`. The UI displays **No data**. All failures with nonzero coverage give a genuine 0%. Both counts once in each topic and once overall.

`SiteBlockers` limits the overall, SEO and GEO scores to 30% when a site is closed to search. It observes page responses in the run cache and reads robots.txt through the same cache, at most one additional request per site domain. See [the conditions](user-guide.md#scoring-and-coverage).

`SeoGeoAuditRuns.ScoreMetricsJson` stores the formula version, overall score, SEO, GEO and category breakdowns, the recommendation count and the limit reasons. Reports are read with the version they were stored with. Earlier records with no metrics retain the v1 percentage of passed checks across all results. Trend lines break at gaps and version changes.

## Network and concurrency

Each discovered site occupies one slot per process. A global audit takes all slots. Site-specific and single-page runs exclude installation checks.

### Site discovery

A site can span several content trees. The first eligible absolute page URL in each tree supplies its host and port. Umbraco resolves the URL using the configured culture domains or the application address. Trees on the same host and port share one report. Explicit domain bindings with a path stay independent. Culture variants on a single tree stay together. The primary root favors a domain binding, then a template, then the lowest ID.

Nodes without a template are skipped while their children remain eligible. For controller-rendered pages, set `Meresoft:SeoGeoAudit:SiteDiscovery:RoutedDocumentTypes` to an array of aliases. The usual excluded paths and document types still apply.

Use `SiteDiscovery:RootMappings` for exceptions. For example, `{ "2002": 1001 }` assigns tree 2002 to primary root 1001. Map a root to itself to isolate it from automatic grouping. A target must be an eligible primary root. Use the resulting site ID for integration credentials and file mappings. Multi-domain trees with independent sites below a shared root require separate top-level trees.

Stored reports keep their original IDs. New findings retain both the site and the source tree. Historical filters include earlier reports from the site's current roots. Existing report totals are preserved.

The audit clients use HTTP port 80 or HTTPS port 443 without proxies or cookies. They limit responses to 8 MiB, revalidate redirects and connect to validated DNS addresses. Site, CDN and language domains must resolve to public addresses. The test host provides a narrow exception for its own loopback address.

## Reports

An export reads batches of 500 rows in the order of severity, check and ID and writes them as they arrive. No database connection is held while a slow client receives a part. If the run is deleted meanwhile, the download breaks instead of ending early. Comparisons and [problems](api.md#problems) are grouped in the database. The number of loaded groups depends on checks, document types and templates and not on pages.

Page results keep the document type and template that applied at the time of the audit. Template names are read when a report is opened.

## Tree traversal

With `Full = true`, the engine saves one run before traversal. `Crawler.CrawlAsync` filters published pages by site, culture, excluded paths and document types. Without a culture it visits all published variants in stable order. Result scopes preserve root and culture even for identical URLs. Scheduled audits use the same path.

```csharp
var run = await service.RunAsync(new AuditOptions
{
    SiteId = primaryRootId,
    Culture = "en-US",
    Full = true
}, ct);
```

| Scope | Checks | Row identity |
|---|---:|---|
| Page | 77 | DocumentId and absolute PageUrl |
| Domain | 16 | URL with scheme, host and port |
| Root and domain | 7 | Domain URL with a root ID fragment |
| Installation | 7 | Empty DocumentId and PageUrl |

Shared checks leave DocumentId empty. With all seven categories selected, three published page variants under one root and domain produce 261 stored rows globally (3 × 77 + 16 + 7 + 7) or 254 for a selected site (3 × 77 + 16 + 7). The reported check total excludes Ignored and NotApplicable rows. An empty tree produces zero. Domain checks can share cached resources within a run.

Three of the seven root checks use the link graph. The engine collects links during traversal, then checks depth, inbound links and orphan pages after the last page batch. If the page limit truncates the crawl, those three checks return Skipped.

The runner flushes a batch after queuing a page that brings the pending count to 400 or more. Parallel workers receive separate scopes and a single writer persists batches. Manual cancellation of a full run records `Cancelled`. The overall timeout records `Failed`. Previously saved batches remain available.

With `Full = false` the engine executes each selected check once using the application base URL from Umbraco ApplicationMainUrl. Configure a valid absolute URL before using this mode. `AuditPageAsync` saves a separate report for the requested document and language.

Quick runs 64 page checks in one stage. Complete adds the 12 deferred page checks, Business Profile, 16 domain checks and four root checks that do not need the link graph. A Complete page audit has two stages within one run. The first saves 80 built-in checks. The second runs 17 deferred checks covering internal and external links, Open Graph images, duplicate titles, descriptions and content, topic depth, HTTP 4xx and 5xx, sitemap consistency and indexability, trailing slashes and five PageSpeed metrics. Installation and post-crawl link graph checks require a site audit. The document widget starts the audit with `background=true`, shows the first stage and polls until the run is `Completed`. The score is calculated once from all results, with the same formula as before. If the second stage fails or is cancelled, the first stage stays stored without a score.

### Request limits and caching

A run allows up to four active HTTP requests per host bucket and spaces starts by at least 25 ms. The response cache keys include URL, language, method and redirect behavior. Concurrent readers share a pending load even when the response cannot enter the bounded cache. Later requests may reload an evicted resource. A cancelled waiter leaves other readers active. If the initiating caller cancels, waiting callers can retry. Failed loads do not poison a subsequent request.

Per-run size budgets are 32 MiB for responses, 8 MiB for sitemap entries, 128 MiB for duplicate indexes, 4 MiB for the robots metadata of sitemap pages, 4 MiB for PageSpeed measurements, 64 MiB for link statuses and 8 MiB for canonical targets. These are cache budgets rather than a process memory cap. The duplicate index can reject a site that exceeds its budget. The run remembers that outcome, so each dependent check reports the error without reading the site again. The separate PageSpeed process cache uses the configured lifetime. See [load measurements](performance.md).

### One cause, one finding

`RunScope` knows which checks a run evaluates and for which pages. When an address fails, the sitemap, link and canonical checks ask it whether `tech.http.page-status` already reports that page and then return `NotApplicable`. The list of audited pages is read from the published tree only when the first failure is met. If the page check is not selected or the profile excludes it, the other checks report the failure themselves.

Link statuses are kept apart from page responses so that links cannot push pages out of the cache. No new address is requested after three quarters of the audit time or of the time of one check.

## Storage and recovery

The migration sequence is GrantAdministratorsAccess → InitialCreate → ResultScopes → ScoreMetrics → AuditLifecycle → AuditProgressColumns → SourceRoots → SiteAuditReports → ResultProfiles → ResultTemplates → IgnoreRules → IgnoreRuleHistory. Only a new installation grants the Administrators group access. An installation at IgnoreRules adds two nullable columns to the existing rules table and keeps all previous reports and permissions. Umbraco applies outstanding steps on startup. See the [upgrade procedure](../README.md#upgrade-an-existing-installation).

Maintenance updates running audit heartbeats and checks for overdue runs on one-minute loops. After five minutes without activity a stale run can be marked Failed. A new audit is required to recheck the scope. Cleanup runs on startup and approximately every 24 hours, removing expired data in batches of 500 while protecting active runs and eligible legacy logs. See [retention settings](configuration.md#scheduling-execution-and-storage).


| Table | Purpose |
|---|---|
| `SeoGeoAuditRuns` | Status, timestamps, trigger, progress and metrics |
| `SeoGeoAuditRunCheckResults` | Per-check outcome, details and duration |
| `SeoGeoAuditSnapshots` | Site and category scores over time |
| `SeoGeoAuditFixLogs` | Original and changed values, user and rollback state |
| `SeoGeoAuditSettings` | Settings, protected credentials |
| `SeoGeoAuditResultScopes` | Site and culture for each scoped result |
| `SeoGeoAuditIgnoreRules` | Accepted findings, expiry, creator and restoration history |
| `SeoGeoAuditLeases` | Scheduler ownership and expiry |

Completed runs can store score snapshots with the run ID, site, culture, capture time, score version, category scores and failure counts by severity. The Dashboard aggregates stored results for the current filters. Changing a filter leaves the original report intact.

### Diagnostic field mappings

Audits read published pages, media metadata and site files. Historical operation logs remain in the database with the original retention policy. The plugin cannot roll back previous changes after upgrade.

Configure `Meresoft:SeoGeoAudit:PropertyMapping:Types:product:en-US:Title` as an ordered array of aliases. Substitute the actual document type and language. The `*` key supplies type defaults. An empty array disables a field.

| Field | Default lookup order |
|---|---|
| Title | metaTitle, seoTitle, pageTitle |
| Description | metaDescription, seoDescription |
| Heading | heading, pageHeading |
| Body | bodyText, mainContent, content |
| Alt, Links, Headings, Text, Author, PublishedDate, UpdatedDate, OpenGraph, Contacts, Schema | Explicit mapping only. See [field mappings](configuration.md#editor-field-mappings). |

### Audit lifetime and retired APIs

Create a separate dependency injection scope for each concurrent audit. The runner and repository share progress and per-site scores through scoped `RunState`. Worker scopes do not own the parent run. Cancelling one run does not cancel other scopes.

Automatic fixes and direct AI providers are unavailable. Use the report recommendations for manual changes. Historical records remain available for reading.
