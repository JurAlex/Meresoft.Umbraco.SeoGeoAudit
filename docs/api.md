# Audit API

[Installation](../README.md) · [Check IDs](checks.md) · [Integrations](integrations.md)

## .NET service

Resolve `Meresoft.Umbraco.SeoGeoAudit.Abstractions.ISeoGeoAuditService` in the request scope. Create a separate DI scope for background jobs. Each method returns `Task<T>` and accepts a final `CancellationToken ct = default`.

| Method | Result T | Behavior |
|---|---|---|
| `RunAsync(AuditOptions options)` | `AuditRun` | Wait for a full crawl or a base URL audit according to `Full`. |
| `GetRunAsync(Guid runId)` | `AuditRun?` | Return `null` for an unknown ID. |
| `GetRecentRunsAsync(int siteId, int limit = 20)` | `IReadOnlyList<AuditRun>` | List site runs, newest first. |
| `DiffAsync(Guid fromRunId, Guid toRunId, int skip = 0, int take = 200)` | `AuditDiff` | Compare the earlier run with the later one. Counts cover all changes, `Entries` holds the requested part and `TotalEntries` their number. |
| `AuditPageAsync(int documentId, string culture)` | `PageAuditResult` | Audit a published variant and save a separate run. |
| `ExportAsync(Guid runId, ExportFormat format, Stream destination)` | `Task` | Use `Csv`, `Json` or `Markdown`. The report is written in parts with asynchronous calls only. An unknown run throws `KeyNotFoundException` before the first write. |

For a published page, pass its numeric ID and culture to the injected service.

```csharp
var report = await service.AuditPageAsync(documentId, "en-US", ct);
var issues = report.Results.Where(r => r.Status == AuditStatus.Failed).ToArray();
```

`AuditOptions` can override `MaxDegreeOfParallelism` and `CheckTimeoutMinutes`. A null value inherits engine configuration. These two overrides are available to .NET callers only. A new .NET AuditOptions defaults to Full=false, Trigger=Manual, IncludeGeo=false and IncludePerformance=false. SiteId, Culture and OnlyChecks default to null. Set Full=true explicitly for a crawl. Management requests use Trigger=Api. The scheduler uses Trigger=Scheduled. See [settings and limits](configuration.md).

## REST and permissions

The base path is `/umbraco/management/api/v1/seogeoaudit`. Send a backoffice token in `Authorization: Bearer <token>` and use `Content-Type: application/json` for JSON bodies. Every controller requires `BackOfficeAccess`.

Policy names below use the `SeoGeoAudit.` prefix. Unless the application supplies custom policies, an authenticated user needs the `admin` role, a `permission` claim matching the full policy name, or, for Read, Run and Export, the SEO GEO Audit section in a user group. With the section, [content start nodes](configuration.md#permissions) decide which sites and pages are available. Changes to integration settings require `SeoGeoAudit.Integrations`. The shared Search Console connection also requires the `admin` role. Business Profile OAuth uses the Integrations policy and access to the selected site.

Without the section, the trusted authentication server must issue the following claims with numeric IDs as strings. Each `SeoGeoAudit.Site` grants access to the entire root report within the assigned policies. Specify `full: true` and that `siteId`. Administrators and section users with access to the content root can access global reports and start unscoped runs. Inaccessible runs are omitted from history and return HTTP 404 by ID.

A page also requires `SeoGeoAudit.Document` for the document ID. To route a finding to an editor, grant both `SeoGeoAudit.Document` and `SeoGeoAudit.Edit` for that document ID. Administrators have access by default. Verify CMS permissions before issuing claims. Missing grants return HTTP 403. Trusted internal service calls bypass REST filters.

Responses carry `Cache-Control: no-store`. When the site uses a database other than SQL Server, or the migrations have not finished, every route except `GET /health` returns 503 with the reason in `detail`.

| Method and path | Policy | Result |
|---|---|---|
| `GET /runs/scope` | Read | Accessible sites, root IDs, cultures, global access flag and active check IDs by category. |
| `GET /dashboard?categories=Technical` | Read | Repeat categories and optionally pass siteId to aggregate matching completed site reports. |
| `GET /runs/{id}/progress` | Run | Owner only. Returns status, planned and processed pages and canCancel. Planned pages can grow during discovery. |
| `POST /runs/{id}/cancel` | Run | Owner only. Request cancellation on the active process, then poll for final status. A finished or unavailable active run returns 409. |
| `GET /runs/{runId}/results/{resultId}/score` | Read | Health and coverage for the result’s page variant. |
| `GET /page/{documentId}?culture=en-US` | Read | Latest matching document results and up to 20 recent completed runs. Use runId to select an earlier report or to poll a page audit by `status`. Results of an unfinished audit are partial and have no score or coverage. `runningRunId` is the page audit in progress, if any. `progress` holds the finished and planned checks of the selected running audit and `canCancel` for its owner. It is null when the audit has ended or runs on another server. |
| `GET /health` | Settings | Plugin health status and sanitized checks. Inspect status even on HTTP 200. |
| `GET /settings/fields` | Settings | Eligible types, compatible property aliases (`body` also lists rich text) and current mappings. |
| `PUT /settings/fields?type=product&culture=en-US` | Settings | Save a mapping for this type and culture. A successful write returns 204. |
| `GET /settings/profiles` | Settings | Document types, profiles with their source, page checks with severities, site thresholds, mappings from the file and saved mappings. |
| `PUT /settings/profiles?type=contactPage&profile=contact` | Settings | Save the audit profile of a type. An empty profile removes the saved value. Returns 204, or 400 for an unknown type or profile. |
| `PUT /settings/profiles/definitions/{name}` | Settings | Save a whole profile: `exclude`, `thresholds` and `severities`. Returns 204, or 400 with the reason. |
| `DELETE /settings/profiles/definitions/{name}` | Settings | Remove the saved profile, which restores the original one. 409 when a document type uses a profile that exists in Settings only. |
| `GET /ignored` | Read | Rules of accessible sites and pages with reason, author and end date. |
| `POST /ignored` | Run and Read | Ignore a failed result: `runId`, `resultId`, `scope` (`Page`, `DocumentType` or `Site`), `reason` up to 500 characters and optional `until` (`2027-01-31`). Returns 201. A second rule with the same reach replaces the first. Results list the possible scopes in `ignoreScopes`. |
| `DELETE /ignored/{id}` | Run | Stop ignoring. Returns 204, or 404 for an unknown or inaccessible rule. |
| `GET /integrations/sites` | Integrations | Configured provider sites visible to the caller. |
| `POST /integrations/{siteId}/test/{provider}` | Integrations | Test one saved connection. Inspect the returned status. |
| `PUT /integrations/{siteId}/business-profile` | Integrations | Supply an OAuth access token as a JSON string over HTTPS, up to 4,096 characters. It replaces a Google sign-in of the site. Success returns 204. |
| `GET /analytics/{siteId}?page=1` | Read and Integrations | Stored provider evidence. PageSpeed results use 20 entries per page. |
| `POST /runs` | Run | Returns `202 Accepted` and `runId` after persistence, `409` for a busy site or `503` for startup failure. |
| `GET /runs` | Read | History filtered by `siteId`, `status`, `from`, `to`, `page` and `pageSize`. |
| `GET /runs/{id}` | Read | Run summary or `404`. |
| `GET /runs/{runId}/results` | Read | Filter by `priority` (P1, P2, P3 or R for failed checks), `category`, `severity`, `status`, `page` and `pageSize`. |
| `GET /runs/{runId}/problems` | Read | Findings grouped by check. See [problems](#problems). |
| `GET /runs/{id}/diff/{fromRunId}` | Read | The newer run comes first in the URL. Unknown IDs return `404`. `page` and `pageSize` (1–200, default 200) select the entries. |
| `POST /page/{documentId}?culture=en-US` | Run and Read | Page results by numeric ID or GUID. Missing documents or unpublished variants return `404`. The response arrives when the audit ends. With `background=true` it is `202 Accepted` and `runId` as soon as the first stage is saved. Starting another background page audit on the site cancels the caller’s unfinished one. |
| `GET /runs/{runId}/export?format=csv` | Export | UTF-8 `audit-{runId}.{extension}` in `csv` (default), `json` or `md`. Sent in parts without `Content-Length`. An interrupted connection means an incomplete report. |
| `GET /settings` | Settings | Current settings with blank secrets. |
| `PUT /settings` | Settings | Submit the editable settings object returned by GET. Success returns `204`, validation errors return `400` and a list of messages. |

Only administrators may change the shared Search Console credentials, start OAuth or complete its callback. Viewing stored provider analytics requires Read, Integrations and access to the site. OAuth starts at `GET /umbraco/backoffice/seogeoaudit/gsc/authorize`. Google returns to `GET /umbraco/backoffice/seogeoaudit/gsc/callback?code=…&state=…`. See [Search Console setup](integrations.md#google-search-console).

Business Profile uses `GET /umbraco/backoffice/seogeoaudit/business-profile/authorize?siteId={siteId}` and `GET /umbraco/backoffice/seogeoaudit/business-profile/callback`. Both need Integrations and site access. See [Business Profile setup](integrations.md#google-business-profile).

## Start a run and read results

Example body for `POST /runs` selecting two checks. Use the site ID returned by `GET /runs/scope` and a published culture. Each site lists its contributing content trees in `rootIds`. A user needs a site grant for each contributing tree to start a grouped audit.

```json
{
  "siteId": 1001,
  "culture": "en-US",
  "full": true,
  "includePerformance": false,
  "includeGeo": false,
  "onlyChecks": ["tech.https.final", "onpage.title.exists"]
}
```

Omit `onlyChecks` or use null to select the entire registry. An empty array selects zero checks. IDs are case insensitive. Unknown IDs return HTTP 400. With `full: true` (REST default), the engine crawls the eligible trees of the selected `siteId` or all sites when omitted. With `full: false`, it uses the application base URL. After ID selection, the engine removes Performance and Geo unless `includePerformance` and `includeGeo` are enabled. Both default to false for manual and scheduled runs.

After `202`, poll `GET /runs/{id}` using the returned ID while the status is `Running`. On completion request `GET /runs/{id}/results?status=Failed`. Check `errorMessage` for failed or cancelled runs.

History and results return `items`, `total`, `page` and `pageSize`. Pages start at 1 and accept 1–200 items. Defaults are 20 runs or 50 results. Supply inclusive UTC bounds for `StartedAtUtc` using `from` and `to`.

Each result includes `id`, `auditRunId`, `checkId`, `category`, `severity`, `status`, `message`, `pageUrl`, `documentId`, `detailsJson` and `durationMs`. History also provides `siteId` and `culture` for page results. Page audits return the array in `results`. Result statuses are `Passed`, `Failed`, `Skipped`, `Error`, `NotApplicable` and `Ignored`. An ignored result retains `originalStatus: "Failed"`. Use `status=Ignored` to retrieve accepted failures.

## Latest site audit

Use `GET /dashboard?categories=Technical&categories=OnPage` with an optional `siteId`. Supply at least one valid category. Omitting all categories returns HTTP 400. The first item is the latest completed site crawl matching the selection. Its ID, the selected categories and site define the result list. The response includes the page count, trends and rankings. The last 30 completed site audits share one timeline. Each point includes `priorityCounts` in P1, P2, P3, execution error and recommendation order. A dash means no assessment. A zero means the audit assessed checks and found no issues at that level. The change uses the most recent comparable result in this window. It matches site roots, cultures, check IDs, severity and assessed and unassessed counts. Equal counts cannot establish whether individual URLs changed. Scheduled site audits are included. Document runs and older records without an explicit scope remain in History. Use `GET /runs?siteAuditsOnly=true` to monitor site runs.

For `GET /runs/{runId}/results`, pass the same repeated `categories` and optional `siteId`. Additional filters are `category`, `severity`, `status`, `checkId`, `url` (substring unless `exactUrl=true`), and `issues=true` (Failed and Error). Filters intersect before pagination. Use `sort=priority` (default), `check`, `url` or `duration` with optional `descending=true`. The export action always downloads the complete run. Use `target=Umbraco` or `target=Developer` for the two sets of failures, `target=Recommendation` for unmet recommendations and `status=Error` for execution errors.

Only failed checks have a priority (P1 High for Critical, P2 Medium for Warning, P3 Low for Info, R for Recommendation). CSV, JSON and Markdown include the priority. Check errors have a separate count. These labels do not change scoring. A matching published metadata field and rendered value can identify an editor action. For templates with fallbacks or empty fields, confirm the template binding before setting `Meresoft:SeoGeoAudit:RenderedFields:<documentTypeAlias>:<propertyAlias>` to true. Use only aliases resolved by the property mapping. Unconfirmed findings go to Developer for diagnosis. A permitted document link and field alias are returned when available. No field value is stored as routing evidence. GET `/settings/fields` includes compatible choices by document type and binding name. PUT accepts ordered alias arrays as described under [field mappings](configuration.md#editor-field-mappings). Explicit page bindings cover text, alt, links, headings, authors, dates, Open Graph, contacts and schema. In addition to site access, a non-administrator needs both SeoGeoAudit.Document and SeoGeoAudit.Edit grants for the document. The results API returns editorVariant for the document route. Restricted exports omit unauthorized field aliases and classify these findings as Developer. Other failures and unknown historical IDs require developer diagnosis. CSV and JSON include `resolutionTarget` (Umbraco or Developer). Markdown separates the two groups and execution errors. Copy task uses the static check catalog and priority only. Share any necessary URL separately with an authorized recipient.

## Problems

`GET /runs/{runId}/problems` returns `items` with one entry for each failed check and each check that could not run. It accepts `siteId`, repeated `categories`, `url` (substring) and `severity`. Entries are ordered by status, severity and `count`, the number of affected pages or sites.

`cause` suggests where to look. It is computed from the document type and template recorded with each page result:

| Cause | Meaning |
|---|---|
| `Template` | At least 90% of the checked pages of one document type and template are affected, and at least three pages |
| `Layout` | The same holds for two or more templates, and every affected template is affected on at least 90% of its pages |
| `Pages` | No template explains the problem |
| `null` | A site check, or a report saved before templates were recorded |

`places` lists up to 20 pairs of `documentType` and `templateId` with `affected` and `checked` pages. `placeCount` is their full number. `templateId` 0 means that the pages have no template. Pass both values to `GET /runs/{runId}/results` together with `checkId` and `status` to list the pages.

## Affected elements

Checks that look for single elements list all of them in one result. `detailsJson` then holds `{"violations":{"total":7,"complete":true,"items":[{"target":"/a.png","note":"312 KB"}]}}`. At most 50 items are stored and `total` counts the rest. Checks that send a request per element normally stop at 50. Broken internal links use the separate Engine probe budgets and still store at most 50 examples. In that case, and when a later request fails, `complete` is `false`. CSV ends with `ViolationCount` and `Violations`, and Markdown tables with `Violations`.

## Comparison

Run and page summaries include `scoreVersion`, `hasScore`, `coverage`, `skippedChecks`, `errorChecks` and `metrics` for SEO, GEO and categories. Since v3 `metrics` also contains `recommendationCount`, `capped` and `blockers` with the reasons for the 30% limit. Results include `profile` and `diagnostic`, and `status` can be `NotApplicable` or `Ignored`. CSV has a `Profile` column, followed by `ScoreLimits` when the run has metrics. Missing breakdowns and counts in v1 are null. Read a page variant score with `GET /runs/{runId}/results/{resultId}/score` and Read permission. Compare `fromScoreVersion`, `toScoreVersion` and `differentScoreVersions` before comparing scores.

The comparison key includes `checkId`, `pageUrl`, `documentId`, `siteId` and `culture`. For variants the URL fragment identifies root, document and culture. The response includes `newIssues`, `resolvedIssues`, `persistentIssues`, `totalEntries` and one page of `entries`. URLs are compared by the rules of the database, usually without regard to case. Missing results are out of scope. Only a transition from `Failed` to `Passed` increases `resolvedIssues`. Match scopes and inspect `currentStatus` before closing an issue.

## Save settings

Read `GET /settings`, edit the relevant fields and submit the entire editable object with `PUT /settings`. Missing sections may revert to defaults. Blank `clientSecret` and `apiKey` preserve existing credentials. Settings apply to all sites.

For a field mapping, pass an eligible type and a language code of up to 20 letters, digits or hyphens, or `*` for all languages. The request body for `PUT /settings/fields?type=product&culture=en-US` can look like this if both properties exist.

```json
{
  "title": ["metaTitle"],
  "description": ["metaDescription"]
}
```

Field mappings have their own endpoint. Host-only options such as SiteDiscovery, RenderedFields and ExternalServices are outside the editable settings object.

## Response and error handling

Use the returned run ID for polling. Do not equate an accepted request with a completed audit or a completed audit with zero failures. Check status, truncated, coverage and hasScore before consuming healthScore. A document link may require documentKey and editorField. Those values depend on permissions and routing evidence. Retired checks can appear in history with their original payload suppressed.

| HTTP status | Recommended action |
|---|---|
| 400 | Validate category names, check IDs, page limits, dates, mapping aliases and JSON types. |
| 401 or 403 | Renew the backoffice session or verify claims and site grants. |
| 404 | Check identifiers, report visibility, language publication and run ownership. |
| 409 | Check for overlapping audits or a run that ended before cancellation. |
| 503 | Inspect application startup and storage logs before retrying. |

Use [the integration guide](integrations.md#connection-test-results) to interpret provider status codes. Keep tokens out of logs, query strings and copied reports.

### Comparing audit configurations

New run summaries expose `metrics.configurationFingerprint`. The versioned digest covers selected checks, severity and weight, effective profiles, exclusions, thresholds, the four link and image budgets and active ignore rule IDs. Page audits use the page's document type. Site audits include the configured mappings, excluded paths and types, draft setting and page limit. Credentials are excluded.

The diff response returns `configurationWarning` with `Different` for changed settings or `Unknown` for missing or unrecognized versions. For current reports, a null warning means the recorded inputs match. Older clients may omit the field. Check site, language, coverage and score version separately. The fingerprint does not capture external link opt-in, provider credentials or the actual pages returned. History displays the warning without changing historical scores or suppressing findings.

Single-run exports have no baseline. Compare the fingerprint and score version in both files before drawing conclusions. CSV includes ConfigurationFingerprint and ConfigurationNote, JSON includes metrics.ConfigurationFingerprint and configurationNote, and Markdown prints the comparison guidance under Health score.

### Document audit modes

Use `mode=Quick` or `mode=Complete` on both POST and GET for a document. Mode names are case insensitive. Unknown values return 400. Explicit modes restrict the latest result, active run and history to that document audit mode. A mismatched run ID returns 404. Omitting the mode preserves the complete POST and legacy GET behavior for site and complete results. New page runs store `metrics.pageMode`. A Quick run uses only non-deferred page checks and excludes the Business Profile integration.

With `background=true`, poll the returned run ID using the same mode and culture. Only completed runs have a final score. Progress and cancellation use the same permissions for either mode.

### Editing page profiles

Settings permission is required. GET `/settings/profiles` returns the page rule catalog, default limits, mappings and profiles. PUT `/settings/profiles/definitions/{name}` with JSON such as `{"exclude":["content.author.present"],"thresholds":{"MinContentWords":150},"severities":{"content.thin":"Recommendation"}}` creates a profile. After a 204 response, refresh the list with GET. Supply the profile’s `?revision={guid}` when replacing it or using DELETE on the same route. A stale revision or deletion of an assigned custom profile returns 409. Clients that omit the revision retain the original unconditional write behavior. Invalid rules return 400. Use PUT `/settings/profiles?type=landing&profile=` to restore the file mapping.

### Grouped findings

GET `/runs/{runId}/problems/groups?by=template&page=1&pageSize=20` requires Read. Use `page`, `documentType` or `template` for `by`. The response contains up to 100 groups per page ordered by descending occurrences, then group key. Filters include siteId, categories, category, checkId, severity, priority, status (Failed or Error) and URL substring. The group count is `total`. Each item counts distinct document URLs in `pages` and matching result rows in `occurrences`. Null keys retain unassigned findings. On the results route use `missingGroup` with the same grouping name to open them.

The existing `metrics.geo` and CSV GEO field carry GEO Readiness. New metrics and exports also count zero-weight Geo findings in GeoRecommendations. Missing historical counts are unknown.

### Finding exceptions

Use `POST /ignored` with Read and Run permissions. The optional `until` date includes the whole UTC day. `DELETE /ignored/{id}` stops applying the decision. `GET /ignored` returns the history, including `restoredAtUtc` and `restoredByUserId` when restored.

For example, to accept a page finding through June 30, 2027, send the following body to `POST /ignored`. Substitute the IDs of a failed result and its run. Choose a scope from the result's `ignoreScopes` array. The server derives the check, document and root from that result.

```json
{
  "runId": "a050bf6b-efa6-4d93-a170-b220b234feba",
  "resultId": "4c3b9ecf-124f-47b6-9dcf-320f78506c91",
  "scope": "Page",
  "reason": "The contact page intentionally contains only a short address and telephone number.",
  "until": "2027-06-30"
}
```

A successful request returns HTTP 201 and the rule's `id`. Use that ID to stop ignoring the finding. Omitting `until` keeps the rule active until someone restores or replaces it.

The run takes an exception snapshot at startup. Results with status Ignored (5) always represent original failures (1). JSON exposes OriginalStatus, CSV retains the message and details list, and Markdown separates ignored failures. Use the results filter `status=Ignored`. Score counters include an independent ignored count.
