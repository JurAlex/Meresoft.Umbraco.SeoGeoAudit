# Changelog

## [Unreleased]

### Fixes

- Plugin health also checks the table of ignored findings.

### Audit changes

- Extended editor field mappings, document variant links and permission-aware report routing.
- Time-limited page, type and site exceptions preserve diagnostic evidence and decision history.
- Group findings by URL, document type or template. GEO Readiness separates zero-weight Geo recommendations.
- Custom page profiles support rule exclusions, severity overrides, thresholds and revision checks.
- Quick and Complete document audits with separate histories.
- Configurable link, image, run and redirect budgets with explicit incomplete coverage.
- History warns when audit configurations differ or cannot be verified. Exports include comparison guidance.
- Concurrent audits keep progress and site scores in separate service scopes.
- Weighted health v4, assessment coverage, category scores and separate SEO and GEO views.
- Duplicate canonical tags produce one critical finding. Relative and absolute Open Graph URLs are compared after resolution.
- Incomplete evidence of a site-wide block now shows a warning without lowering the score. Older reports retain their original caps.
- History counts only a verified pass as a resolution. It distinguishes regressions from findings without a baseline.
- The new IgnoreRuleHistory migration adds nullable restoration metadata to existing ignore rules.

## [1.0.0]

### Features

- 107 checks across Technical, OnPage, Content, Schema, Performance, Geo and Umbraco. See the [catalog](docs/checks.md) for rules and recommendations.
- Manual and scheduled runs, published page audits, history, comparisons and CSV, JSON and Markdown exports.
- Findings grouped by problem with the likely cause: a template, the shared layout or individual pages.
- Checks of images, links, headings, sitemap URLs and language links list every affected element, up to 50 per page.
- Every audited page must open: HTTP errors, redirect loops and redirects to HTTP are found even without a sitemap.
- Broken internal links and images, each address requested once per audit. Pages of other hosts are requested only when `Scope.CheckExternalLinks` is on.
- The canonical URL must open directly and be indexable.
- Priority trends, sortable findings and full-run export on Dashboard.
- Separate editorial and developer findings in reports. Copy task uses catalog guidance without sending data to an external model.
- Umbraco 17 dashboard, history, settings, diagnostics, integration analytics and document widget.
- Search Console, PageSpeed Insights and Google Business Profile clients and an `llms.txt` generator.
- Multi-root site discovery, language-aware result scopes and configurable domain mappings.
- Weighted health v3, assessment coverage, category scores and separate SEO and GEO views.
- Audit profiles by document type, in the configuration file or in Settings. Checks without a meaning for the page are Not applicable and do not lower coverage.
- The score is limited to 30% while a site is closed to search engines, with the reason next to it.
- Nine debatable checks are recommendations without influence on the score. Unused media is a CMS diagnostic, also without influence.
- The document widget shows the findings of a page audit in seconds. Checks of links, the whole sitemap and PageSpeed Insights finish in the background with a progress bar and a cancel button, then the score appears.
- Audit progress, cancellation, scheduled-run coordination, stale run recovery and retention.
- Read-only diagnostics and protected provider credentials.
- The package adds its settings to the `appsettings.json` schema of the site.
- A new installation opens the section to administrators. Upgrades leave user groups unchanged.
- User groups with the SEO GEO Audit section can read, run and export audits within their content start nodes. No claims from the host are needed. Settings and integrations stay with administrators.
- Saved settings, field mappings and profiles apply on every server of a load-balanced site without a restart.
- Findings can be ignored for a page, a document type or a site, with a reason and an optional end date. They return after that date.
- Audit profiles can be created and changed in Settings, including limits and the severity of page checks.
- **Fix in Umbraco** also covers missing main headings, content length, image alternatives, link texts and broken links when the affected text comes from a mapped field.
- Links between pages: pages that nothing links to, pages with a single link and pages more than three clicks from the home page.
- Addresses: a missing page must answer HTTP 404, and a site or a page must not open at two addresses that differ in www or a trailing slash.
- Open Graph images must open as pictures. Broken links to other sites are found when `Scope.CheckExternalLinks` is on. It is off by default.
- Checks of links between pages, addresses, Open Graph images and other sites are recommendations and do not change the score.
- Google Business Profile connects with a Google sign-in for each site and renews its access. A supplied access token still works.
- **Connect with Google** in Settings opens the sign-in for Search Console and Business Profile.

### Fixes

- The package installs on Umbraco 17.8.1 and later 17 releases with AngleSharp 1.10.0 or later. It used to require the newest releases available when it was packed.
- A page audit downloads each sitemap page once even when the site does not fit in the response cache. With 2,073 URLs it took 108 seconds instead of 163 in the [load test](docs/performance.md), with the same results.
- Exports are written while they are read and comparisons run in the database. Neither loads a whole report into memory. See the [measurements](docs/performance.md#large-reports).
- Concurrent requests share a load when the response cache reaches capacity. The repeated [load tests](docs/performance.md) recorded one request per page and one sitemap request in each pass.

- The server log records the stack trace of failed runs, scheduled audits, maintenance and checks together with the run ID. A failing check is logged once per run. Reports and API responses still show only the exception type.
- Saved settings that cannot be decrypted after a Data Protection key loss no longer break startup. Scheduled audits stay off and diagnostics report `Unreadable` until the keys are restored or the settings are saved again.
- Schedules with more than 49 days between runs, such as quarterly ones, now start. A changed schedule takes effect within an hour.
- Diagnostics no longer require exactly 97 checks. The host health registration has the tag `seogeoaudit` and can be turned off with `HealthCheck:Enabled`.
- Administrators can connect Search Console in the browser again. Umbraco 17 answered the sign-in address with HTTP 401.
- Regular expressions over site content stop after two seconds. The affected check records an error instead of occupying a worker.
- Sitemaps with a DTD are rejected and a sitemap index is limited to 500 files. Checks that need a larger sitemap record an error.

- One cause gives one finding. A missing title, description or H1 no longer fails the length, uniqueness and keyword checks as well.
- A page that does not open is reported once and not again by the sitemap, link, redirect and canonical checks.
- `tech.meta-robots.follow` reads the robots meta tag and X-Robots-Tag, as its description says. Both robots directive checks understand `none`.
- `tech.robots.ai-crawlers` is merged into `geo.ai-crawlers.allowed`. Stored results stay readable.
- Organization and WebSite markup is checked once per site and origin instead of on every page.

- On a site without SQL Server the plugin stays off with one log entry and explains the reason in its section and in diagnostics. It used to fail on every request.
- A database chosen in the Umbraco installer is used without a restart.
- Every numeric setting has a lower and an upper limit. Excluded paths that would exclude the whole site are rejected.
- Only an administrator can connect Search Console, because the connection is shared by all sites.
- On large sites, long texts no longer stop the checks of unique titles and descriptions. Only the comparison of texts ends with an error.
- The document widget no longer misses a page audit that ends while its report is being read.
- A withdrawn Google consent is reported as `access_denied`, not as `unavailable`.
- All API responses carry `Cache-Control: no-store`. A Business Profile token is limited to 4,096 characters.

### Upgrade notes

- Scores change without any change to the site. Stored reports keep their version and value, trends break at the version change and comparisons show a warning.
- User groups that already have the section can now read, run and export audits within their start nodes. Review these groups before upgrading.
- The migration `ResultProfiles` adds one nullable column and `ResultTemplates` two. `IgnoreRules` adds a table.
- `ExportAsync` writes to a stream supplied by the caller and `DiffAsync` returns the entries in parts.
- CSV exports end with `ViolationCount` and `Violations`.
- `IAutoFix`, `AutoFixResult`, `ApplyFixAsync`, `AutoFixable` and the AiVisibility options are removed. Keys left in the configuration or in saved settings are ignored.
- Settings saved outside the new limits are moved to the nearest limit at startup. The log names them. The same values in the host configuration stop startup.
- To connect Search Console a user now needs the admin role. An existing connection keeps working.

### Quality checks

- Three scenarios per audit check. Integration tests cover published documents, comparisons, read-only audit behavior and simulated provider responses.
- Every pull request is built and tested on GitHub with SQL Server, a browser, a vulnerability check and exact dependency versions.
- Playwright exercises the Lit components in a test shell and the backoffice on a running Umbraco site.

### Operational considerations

- Use a [full crawl](docs/architecture.md#tree-traversal) for a multisite report.
- AutoFix and rollback are retired. Complete any required rollback before upgrading.
- Google Business Profile requires a site mapping and a Google sign-in or access token. Diagnostics require Settings access.
- Source builds require Node.js and npm. See the [installation guide](README.md).
