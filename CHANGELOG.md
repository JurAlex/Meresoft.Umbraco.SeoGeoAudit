# Changelog

## [1.0.0] — In development

### Features

- 97 checks across Technical, OnPage, Content, Schema, Performance, Geo and Umbraco. See the [catalog](docs/checks.md) for rules and recommendations.
- Manual and scheduled runs, published page audits, history, comparisons and CSV, JSON and Markdown exports.
- Priority trends, sortable findings and full-run export on Dashboard.
- Separate editorial and developer findings in reports. Copy task uses catalog guidance without sending data to an external model.
- Umbraco 17 dashboard, history, settings, diagnostics, integration analytics and document widget.
- Search Console, PageSpeed Insights and Google Business Profile clients and an `llms.txt` generator.
- Multi-root site discovery, language-aware result scopes and configurable domain mappings.
- Weighted health v2, assessment coverage, category scores and separate SEO and GEO views.
- Audit progress, cancellation, scheduled-run coordination, stale run recovery and retention.
- Read-only diagnostics and protected provider credentials.

### Fixes

- The package installs on Umbraco 17.8.1 and later 17 releases with AngleSharp 1.10.0 or later. It used to require the newest releases available when it was packed.
- Concurrent requests share a load when the response cache reaches capacity. The repeated [load tests](docs/performance.md) recorded one request per page and one sitemap request in each pass.

- The server log records the stack trace of failed runs, scheduled audits, maintenance and checks together with the run ID. A failing check is logged once per run. Reports and API responses still show only the exception type.
- Saved settings that cannot be decrypted after a Data Protection key loss no longer break startup. Scheduled audits stay off and diagnostics report `Unreadable` until the keys are restored or the settings are saved again.
- Schedules with more than 49 days between runs, such as quarterly ones, now start. A changed schedule takes effect within an hour.
- Diagnostics no longer require exactly 97 checks. The host health registration has the tag `seogeoaudit` and can be turned off with `HealthCheck:Enabled`.
- Regular expressions over site content stop after two seconds. The affected check records an error instead of occupying a worker.
- Sitemaps with a DTD are rejected and a sitemap index is limited to 500 files. Checks that need a larger sitemap record an error.

### Quality checks

- Three scenarios per audit check. Integration tests cover published documents, comparisons, read-only audit behavior and simulated provider responses.
- Playwright exercises the Lit components in a test shell and the backoffice on a running Umbraco site.

### Operational considerations

- Use a [full crawl](docs/architecture.md#tree-traversal) for a multisite report.
- AutoFix and rollback are retired. Complete any required rollback before upgrading.
- Google Business Profile requires a site mapping and access token. Diagnostics require Settings access.
- Source builds require Node.js and npm. See the [installation guide](README.md).
