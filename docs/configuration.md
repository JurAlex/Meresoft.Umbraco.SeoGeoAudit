# Administrator guide

[Install and upgrade](../README.md) · [User guide](user-guide.md) · [Check catalog](checks.md) · [Google setup](integrations.md)

## Where to change a setting

Use **SEO GEO Audit → Settings** for shared options. Enter list items one per line. **Save** persists global options across restarts. **Save fields** stores the selected document type and language mapping separately. Save pending changes before testing a provider. Settings apply to subsequent runs. Stored scores do not change retroactively.

The configuration root is `Meresoft:SeoGeoAudit`. Start with [the example](../README.md#configuration) in appsettings.json. Use double underscores instead of colons in environment variables. Saved database options override the corresponding application defaults. After a change to the host configuration, restart the application and verify the effective values in Settings. Site discovery, rendered field confirmations and external site mappings belong in host configuration. Preserve ASP.NET Core Data Protection keys across restarts and share the key ring across application instances.

## Evaluation thresholds

All eight integer settings below belong under `Thresholds`. A limit itself passes. The minimum must be strictly lower than the maximum in each length pair. Use nonnegative limits and check the published response before adjusting a rule to match a template.

| Key | Default | Unit and effect |
|---|---:|---|
| TitleLengthMin | 50 | Shorter trimmed title fails [title length](checks.md#onpagetitlelength). |
| TitleLengthMax | 60 | Longer trimmed title fails. Count the brand suffix if rendered. |
| DescriptionLengthMin | 120 | Shorter trimmed description fails [description length](checks.md#onpagedescriptionlength). |
| DescriptionLengthMax | 160 | Longer trimmed description fails. |
| MinContentWords | 300 | Minimum main-text words for [thin content](checks.md#contentthin). Configuration requires at least 50. |
| MinInternalLinks | 3 | Minimum same-host anchor count for [internal links](checks.md#onpagelinksinternal-count). |
| MaxImageSizeKb | 200 | Maximum image size in units of 1,024 bytes. [Oversized images](checks.md#perfimagesoversized) also applies a fixed 100 KB cap outside WebP and AVIF. |
| MaxDomSize | 1500 | Maximum parsed HTML element count for [DOM size](checks.md#perfdom-size). Text nodes are excluded. |

Length checks count UTF-16 code units, so a displayed character can span multiple units. Changing MinContentWords affects only the thin content check. Citation, summary and data-backed content tests have separate fixed gates. Weights, P1–P3 mapping, PageSpeed limits for individual metrics, similarity and other rule cutoffs are fixed in the [catalog](checks.md). See [scoring](user-guide.md#scoring-and-coverage) for the calculation.

## Scheduling, execution and storage

| Key | Default | Behavior |
|---|---|---|
| Enabled | true | Master scheduling gate. Setting false stops scheduled starts. Manual audit endpoints and stored reports remain available. |
| Schedule.Enabled | true | Both switches must be true for scheduled audits. |
| Schedule.Cron | `0 3 * * *` | Five UTC fields for minute, hour, day of month, month and day of week. Default is daily at 03:00 UTC. Keep a valid expression even when disabled. |
| Engine.MaxDegreeOfParallelism | 4 | Concurrent work items, 1–16. Start low on a shared server. HTTP limits still apply. |
| Engine.AuditTimeoutMinutes | 60 | Whole-run deadline in minutes, 5–720. Exceeding it fails the run. Link checks stop requesting new addresses after three quarters of it. |
| Engine.CheckTimeoutMinutes | 5 | Deadline for one check in minutes, 1–60. An individual timeout records Error. |
| Engine.MaxLinksPerPage | 500 | Distinct internal links per page (1–10000). |
| Engine.MaxImagesPerPage | 200 | Distinct internal image addresses per page (1–10000). |
| Engine.MaxLinkTargetsPerRun | 50000 | Unique link and image probe targets per run, including redirect destinations (1–1000000). |
| Engine.MaxLinkRedirects | 10 | Redirects followed per link or image probe (0–20). |
| Engine.MaxPagesPerRun | 10000 | Cap of 1–1,000,000 on eligible page variants in a full crawl. A truncated run can finish with partial results. |
| Storage.RetentionMonths | 12 | Keep history for 1–60 months. Expired reports, results, snapshots and eligible legacy logs are cleaned in batches. Export records you need before shortening retention. |
| Storage.FixRollbackDays | 30 | Legacy log protection period, 0–365 days. Hidden from Settings and preserved on save. Zero removes the additional time protection. No rollback operation is available. |

For a Monday 02:15 UTC run use `15 2 * * 1`. Scheduled runs crawl all eligible sites with Technical, OnPage, Content, Schema and Umbraco selected. The scheduler does not remember Dashboard selections. To include Performance or Geo, select them manually or pass the corresponding [API flags](api.md#start-a-run-and-read-results). A shared database lease coordinates the scheduler across nodes. Keep the application running at the scheduled time. A changed or disabled schedule takes effect within an hour, without a restart. Rare schedules such as quarterly `0 3 1 */3 *` are supported.

## Crawl scope and site identity

| Key | Default | Behavior |
|---|---|---|
| Scope.ExcludePaths | `["/umbraco", "/api", "/health"]` | Exclude the path and its descendants. Use paths without hostname or query. For example, /api matches /api/orders but leaves /apiary eligible. |
| Scope.ExcludeDocumentTypes | `[]` | Exclude matching document type aliases, case-insensitive. Use aliases rather than display names. |
| Scope.IncludeDrafts | false | If true, relax the draft-state exclusion on published variants. Unpublished-only nodes still fail the publication requirement. Public HTML is fetched without a preview session. |
| SiteDiscovery.RoutedDocumentTypes | `[]` | Aliases rendered by a controller without a template. The page still needs a resolvable public URL. |
| SiteDiscovery.RootMappings | `{}` | Map a top-level tree ID to its primary site ID. A self-mapping isolates that tree. |

The following fragment goes inside `Meresoft:SeoGeoAudit`. Replace the IDs and aliases with values from your site. Here, tree 2002 joins 1001 and 3003 stays independent.

```json
{
  "SiteDiscovery": {
    "RoutedDocumentTypes": ["catalogLanding"],
    "RootMappings": { "2002": 1001, "3003": 3003 }
  }
}
```

Check the resulting site and root IDs with `GET /runs/scope` under the [API base path](api.md#rest-and-permissions). Grouping affects site selection, permissions and credential lookup. See [discovery rules](architecture.md#site-discovery). Crawl exclusions do not guarantee that sitemap, link or installation checks will ignore references to those paths.

## Editor field mappings

In **Settings → SEO field mappings**, choose the document type, language code or `*` and compatible fields, then **Save fields**. TextBox and TextArea work for all groups. The table below lists additional supported editors. Choose **Default** for the built-in alias order or **Disabled** to prevent editorial routing for that field. A specific culture mapping takes precedence over the type's `*` mapping. Use the configuration form below for ordered alias lists.

| Key under the plugin root | Default | Meaning |
|---|---|---|
| PropertyMapping.Types.{alias}.{culture}.Title | metaTitle, seoTitle, pageTitle | Candidate fields for title presence, length and uniqueness. |
| PropertyMapping.Types.{alias}.{culture}.Description | metaDescription, seoDescription | Candidate fields for description presence, length and uniqueness. |
| RenderedFields.{alias}.{property} | false | Explicit confirmation by the site owner that the template uses this property. Applies across cultures for this type. |

```json
{
  "PropertyMapping": {
    "Types": {
      "product": {
        "*": { "Title": ["browserTitle"], "Description": ["searchSummary"] },
        "en-US": { "Title": ["englishTitle"], "Description": ["searchSummary"] }
      }
    }
  },
  "RenderedFields": {
    "product": { "searchSummary": true }
  }
}
```

The following keys also live under `PropertyMapping.Types.{alias}.{culture}`. Each takes an ordered alias array, for example `"Text": ["articleBody"]`. All start empty. Configuring one of these fields confirms that the template uses it. Only bind properties that directly control the reported output, and verify your implementation for all mapped checks.

| Key | Check family | Additional editors |
|---|---|---|
| Alt | Missing or empty image alt text | RichText |
| Links | Internal links, broken targets and anchor text | RichText, MultiUrlPicker |
| Headings | H1, heading content and hierarchy, question headings | RichText |
| Text | Thin or duplicate content, citations, structure, introductions and FAQ | RichText |
| Author | Author presence and metadata | None |
| PublishedDate, UpdatedDate | Publication, update and freshness | DateTime, DateTimePicker |
| OpenGraph | Open Graph metadata | MediaPicker3 |
| Contacts | Contact consistency and Business Profile comparison | RichText, MultiUrlPicker |
| Schema | Article, product, review, FAQ, LocalBusiness, sameAs, generated and required fields | None |

The audit first needs a document and a matching property. A nonempty published value matching the trimmed rendered title or description confirms the binding. For empty fields or template transformations, set RenderedFields only after verifying the view. A nonempty field with a missing rendered tag still needs developer investigation. An empty alias list disables lookup for that field. Mapping changes where a failure appears and leaves the score unchanged. The installation-wide empty SEO fields check has its own fixed aliases.

## Audit profiles

A profile names the page checks that have no meaning for a document type. Those checks return **Not applicable** and leave the score and coverage untouched. In **Settings → Audit profiles** choose a document type and a profile, then **Save profile**. The change applies to the next audit without a restart. A value saved in Settings takes precedence over the file. Other types use `default`.

| Profile | Checks that do not apply |
|---|---|
| default | None |
| article | schema.product |
| product, home | Product excludes schema.article. Home excludes schema.article and schema.product. Both also exclude content.author.present, content.author.schema, content.published-date, content.updated-date, content.freshness, content.faq.block, content.question-headings, content.citations, geo.quotes.data-backed, geo.topic-depth |
| listing, contact | The editorial checks listed above and content.thin. Schema checks remain conditional. |

In **Settings → Edit page rules**, select a source and enter a new name (1–50 ASCII letters, digits, hyphens or underscores) to copy its rules. Keep the existing custom name to update that profile. Supplied and file definitions are read-only. The built-in article and product names explicitly identify the corresponding schema even on generic document aliases. A custom copy inherits the rule choices and uses normal schema detection.

Leave threshold fields blank to inherit the site values. Choose Default to inherit a check's severity, Disabled for Not applicable, Critical for weight 10, Warning for 3, Info for 1, or Recommendation for zero. Save page rules and assign the profile to a document type. Reset to default replaces the draft with default rules. Remove assignments before deleting a profile. Reload Settings on a revision conflict. Changes affect subsequent runs only.

Define more profiles in the configuration file:

```json
{
  "Profiles": {
    "DocumentTypes": { "contactPage": "contact" },
    "Definitions": {
      "landing": { "Exclude": ["content.faq.block"], "Thresholds": { "MinContentWords": 150 } }
    }
  }
}
```

`Severities` maps page check IDs to severity names. Omit disabled IDs from it. `Exclude` accepts page checks only and replaces the whole list of a supplied profile. `Thresholds` accepts the names from [evaluation thresholds](#evaluation-thresholds). An unknown profile, check or threshold in the file stops startup with a message that names it. A saved value whose profile no longer exists is ignored with a warning in the log.

## Google integration keys

All providers default to disabled. The following keys are relative to the plugin root. See [setup, data flow and troubleshooting](integrations.md) for credentials and expected results.

| Key | Default | Purpose |
|---|---|---|
| Integrations.GoogleSearchConsole.Enabled | false | Allow Search Console reporting. |
| Integrations.GoogleSearchConsole.ClientId | empty string | OAuth web application identifier. |
| Integrations.GoogleSearchConsole.ClientSecret | empty string | Confidential OAuth credential. |
| Integrations.PageSpeedInsights.Enabled | false | Allow PageSpeed measurements for eligible pages. |
| Integrations.PageSpeedInsights.ApiKey | empty string | Credential for PageSpeed requests. |
| Integrations.PageSpeedInsights.MaxPagesPerRun | 50 | Positive page budget per full run for remote measurements. Desktop and mobile share a slot. Local performance rules remain eligible beyond the cap. |
| Integrations.PageSpeedInsights.CacheHours | 24 | Process cache lifetime in hours per URL and strategy. Use 0 to disable reuse across runs. |
| Integrations.GoogleBusinessProfile.Enabled | false | Allow location comparisons with LocalBusiness markup. |
| ExternalServices.Sites.{siteId}.Domain | unset | Exact hostname identifying one configured site. |
| ExternalServices.Sites.{siteId}.SearchConsoleProperty | unset | Verified property for this site, such as sc-domain:example.org. |
| ExternalServices.Sites.{siteId}.BusinessLocation | unset | Business Profile location resource, such as locations/123456. |

Use a secret store for keys. Blank secret inputs preserve saved credentials. Disable a provider before revoking its access. Legacy AiVisibility options are inactive. No AI provider credentials, queries or budgets are required.

## Permissions

Give users backoffice access and the appropriate section access. The default policies accept the admin role or a trusted `permission` claim with the full name below. Section visibility alone does not grant API access. Custom authorization policies can replace these defaults.

| Policy | Access |
|---|---|
| SeoGeoAudit.Read | Read reports, scope, Dashboard, page history and comparisons. |
| SeoGeoAudit.Run | Start audits and monitor or stop owned runs. The page action also needs Read. |
| SeoGeoAudit.Export | Download the full authorized report. |
| SeoGeoAudit.Settings | View and save global settings and field mappings, read diagnostics. |
| SeoGeoAudit.Integrations | Authorize providers, test connections and manage credentials. Analytics also needs Read. Editing integrations in Settings also needs Settings. |

For a non-admin reviewer, issue Read and `SeoGeoAudit.Site` claims for permitted numeric root IDs. For a grouped crawl grant every contributing root. To audit a document add Run and a `SeoGeoAudit.Document` claim for its numeric ID. Verify underlying CMS access before issuing claims. Reserve global runs and reports for administrators. Test both an allowed document and a denied document after changing permissions.

## Diagnostics and troubleshooting

Use **Settings → Refresh diagnostics** or authenticated `GET /health` under the plugin API. Read the returned status even on HTTP 200. This is an application health check, independent of the SEO score. It reports configuration validation, scheduler state, registry consistency, database readiness, overdue runs and the last successful completion in UTC.

The same check is registered in the host's ASP.NET Core health report as `Meresoft.SeoGeoAudit` with the tag `seogeoaudit`. Use the tag to select or exclude it with `HealthCheckOptions.Predicate`. Set `Meresoft:SeoGeoAudit:HealthCheck:Enabled` to `false` in the host configuration and restart to leave it out, for example when the shared endpoint drives a load balancer. Backoffice diagnostics stay available.

| Symptom | What to check |
|---|---|
| Degraded | Look for a failed or stopped scheduler and overdue runs. A disabled schedule is intentional when configured. |
| Settings unreadable | The Data Protection keys that encrypted the saved settings are missing. The plugin runs on the application configuration with scheduled audits off, and the stored settings are left untouched. Restore the key ring and restart. Alternatively, save Settings again to replace them (this requires the Integrations permission), then re-enter provider secrets and enable the schedule. |
| Unhealthy | Validate settings, SQL connectivity, seven table mappings and the check registry. Inspect application logs for startup errors. |
| No data or missing chart bars | Verify selected sites and categories, completed site audits and assessed rows. Check skips, errors and publication state. |
| Audit already running | Wait for the competing site or global run. Only the owner on the active process can cancel it. Stale runs are eligible for recovery after five minutes without activity. |
| Truncated or timed out | Narrow the scope or review page and time limits. Check source-server capacity before increasing concurrency. |
| Outbound address denied | Check public DNS for every target and redirect, including CDN hosts. Use standard HTTP(S) ports. Private, loopback and mixed public/private DNS answers are blocked by the ordinary audit client. |
| Provider panel empty | Save settings, verify domain and credentials, test the connection, then run the relevant category. Refresh only rereads stored data. |
| Changes missing after restart | Check database overrides, the Data Protection key ring and the application identity on each node. |
| Access denied or missing report | Verify policies and site/document grants. Inaccessible reports may return 404. See [API permissions](api.md#rest-and-permissions). |

## Input limits

Each page budget accepts 1–1,000,000 variants to bound run counters and result volumes. PageSpeed cache hours range from 0 (disabled) to 8,760 (one year). Cron expressions have five fields and at most 256 characters. Provider identifiers, keys, secrets and Business Profile tokens accept up to 8,192 characters each. These are plugin input budgets. Do not send credentials in URLs.

An empty exclusion list disables path exclusions. Individual entries must start with a slash and cannot contain surrounding whitespace, a query or a fragment. Minimum lengths and link counts are nonnegative. DOM and image limits are positive, with an image limit of 2,097,151 KiB to keep the corresponding byte count within a signed 32-bit integer.

### Internal link coverage

The broken-link check ignores fragments and counts an address once, in the first category where it appears. Candidates above the page or run limit never enter the probe queue. The run budget is shared across pages, images and redirect chains. A GET retry for a failed HEAD uses the same slot. A repeated URL confirms a loop. Reaching the redirect limit alone leaves the destination unverified. The previous fixed limit was 20 redirects.

If any target remains unverified, the result reports the count and is Skipped unless there are confirmed failures. Those remain Failed with incomplete evidence. The 2,073-link page in the earlier load report exceeds the default 500-link budget. Raise MaxLinksPerPage for equivalent coverage when repeating that benchmark.
