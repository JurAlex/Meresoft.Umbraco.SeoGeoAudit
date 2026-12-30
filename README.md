# Meresoft.Umbraco.SeoGeoAudit

A free, MIT licensed plugin for Umbraco 17 by [Meresoft](https://meresoft.com/). It checks technical SEO, structured data and content visibility in generative search (GEO). It includes 107 read-only checks and recommendations.

[User guide](docs/user-guide.md) · [Scoring](docs/user-guide.md#scoring-and-coverage) · [Configuration](docs/configuration.md) · [Checks](docs/checks.md) · [API](docs/api.md) · [Integrations](docs/integrations.md) · [Architecture](docs/architecture.md) · [Testing](docs/testing.md) · [Load measurements](docs/performance.md) · [Changelog](CHANGELOG.md)

> **Run audit** [crawls the content tree](docs/architecture.md#tree-traversal) and produces one report for published documents. For a single document, choose **Quick** after an edit or **Complete** for a wider review, then select **Audit this page**. By default the crawler visits every published language variant.

## Choose a starting point

| Goal | Start here |
|---|---|
| Find and fix a problem on a published page | [Document audits](docs/user-guide.md#checking-one-document) and [finding details](docs/user-guide.md#working-through-findings) |
| Track site-wide changes | [Dashboard](docs/user-guide.md#reading-charts-and-rankings) and [History](docs/user-guide.md#history-and-comparisons) |
| Understand a score | [Worked calculation](docs/user-guide.md#scoring-and-coverage), [adjustable thresholds](docs/configuration.md#evaluation-thresholds) and [all 107 rules](docs/checks.md) |
| Configure access and scheduling | [Administrator guide](docs/configuration.md) and [diagnostics](docs/configuration.md#diagnostics-and-troubleshooting) |
| Connect a Google service | [Provider guide](docs/integrations.md) |
| Integrate with your application | [REST and .NET API](docs/api.md) and [architecture](docs/architecture.md) |

## Compatibility and installation

Target Umbraco 17.8.1 or a later 17 release on .NET 10 with SQL Server and a configured `ConnectionStrings:umbracoDbDSN`. SQLite is not supported: the site keeps working, the plugin stays off and its section explains why. Ensure the web application can reach public page URLs, resolve all public hosts, persist Data Protection keys and apply database migrations. Localhost and private addresses are blocked by the standard audit HTTP client.

### Install from NuGet

```bash
dotnet add package Meresoft.Umbraco.SeoGeoAudit
```

Use a single plugin reference. Remove an existing project reference to the same assembly when switching to the package. Start the site, inspect migration logs, [open the section to other groups](#open-the-section-to-other-groups) if needed and follow the [acceptance checklist](#acceptance-checklist). The package also adds its settings to the `appsettings.json` schema, so editors suggest names and values. Installation was verified on new Umbraco 17.9.0 sites with SQL Server and with SQLite.

### Open the section to other groups

A new installation opens the section to the **Administrators** group once. If you remove that access later, it stays removed. For any other group open **Users → User groups**, add **SEO GEO Audit** to its sections, save and reload the backoffice. Its members can read, run and export audits [within their content start nodes](docs/configuration.md#permissions). Do the same for administrators on a site without SQL Server, where the plugin stays off, or when you upgrade a preview version that did not have the section open.

## Install from source

Use the .NET 10 SDK selected by `global.json`, Umbraco 17.8.1 or a later 17 release, SQL Server and a configured `ConnectionStrings:umbracoDbDSN`. Building against Umbraco 17.9.0 backoffice types requires Node.js 24.13+ and npm 11+. Run the Bash commands from the repository root.

Set the site path and reference the plugin. This example assumes a sibling web project.

```bash
SITE=../MySite
PLUGIN=src/Meresoft.Umbraco.SeoGeoAudit
dotnet add "$SITE/MySite.csproj" reference "$PLUGIN/Meresoft.Umbraco.SeoGeoAudit.csproj"
dotnet build "$SITE/MySite.csproj"
```

Building the library type-checks TypeScript and creates five ES modules when the sources change. To verify the frontend and publish the site, run the following commands.

```bash
npm ci
npm run build:backoffice
dotnet publish "$SITE/MySite.csproj" -c Release
```

ASP.NET Core serves the modules as static web assets. Check for `wwwroot/App_Plugins/SeoGeoAudit/*.element.js` in the published site. Umbraco resolves `@umbraco-cms/backoffice/*` imports. The published server runs without Node.js. The plugin embeds its manifest and leaves the site's own manifest intact. Remove duplicate registrations from earlier manual installations.

At `RuntimeLevel.Run`, migrations create eight `SeoGeoAudit*` tables. Back up the database and verify schema permissions before the first start.

## Upgrade an existing installation

1. Finish any required historical AutoFix rollback in the previous version. The current version has no automatic editing or rollback UI. Export reports you need to retain.
2. Pause scheduled starts, finish active audits and back up the SQL database, application, configuration and Data Protection keys. Record a known report ID and its totals.
3. Update the existing package reference or source reference. Remove obsolete manually deployed plugin files and duplicate manifests. Deploy matching backend and browser assets together.
4. Start one application instance with schema permissions. Allow Umbraco to apply the remaining migrations from its recorded state. Keep the existing audit tables and migration state intact. Upgrading from the IgnoreRules state adds restoration metadata through the IgnoreRuleHistory migration. See [migration order](docs/architecture.md#storage-and-recovery).
5. Verify the previous report in History, the eight tables, saved configuration, site grouping, permissions and diagnostics. Restart and confirm that the previous report still opens. Run a fresh audit before comparing scores.
6. Resume scheduling when all instances use the same build. If the upgrade fails, stop new starts, inspect migration logs and restore the matching pre-upgrade application and database backup together.

Legacy reports may lack scores by category, explicit site scope or field bindings. Historical IDs remain available in History. Direct AI provider checks are retired. Remove obsolete provider credentials from deployment configuration.

## Configuration

See the [complete settings reference](docs/configuration.md) for all defaults, ranges and mapping examples. Add this section to the site's `appsettings.json`. This example disables scheduling for manual testing. The default schedule runs daily at 03:00 UTC.

```json
{
  "Meresoft": {
    "SeoGeoAudit": {
      "Enabled": true,
      "Schedule": { "Enabled": false, "Cron": "0 3 * * *" },
      "Engine": {
        "MaxDegreeOfParallelism": 4,
        "AuditTimeoutMinutes": 60,
        "CheckTimeoutMinutes": 5,
        "MaxPagesPerRun": 10000
      },
      "Storage": { "RetentionMonths": 12 },
      "Thresholds": { "MinContentWords": 300, "MaxImageSizeKb": 200, "MaxDomSize": 1500 }
    }
  }
}
```

- `Scope` excludes `/umbraco`, `/api` and `/health` by default. Supply document type aliases in `ExcludeDocumentTypes`.
- `Engine` allows 1–16 concurrent tasks, 5–720 minutes per run, 1–60 minutes per check and 1–100,000 pages. `MaxPagesPerRun` limits page variants. Truncated REST reports include `truncated: true` and an explanation in `errorMessage`.
- In `Thresholds`, the minimum title and description lengths must be lower than their maxima. Every threshold has a [range](docs/configuration.md#evaluation-thresholds). OnPage uses these length settings and the internal link threshold.
- `Storage` accepts 1–60 months of retention.
- Global database settings saved through **Settings** override application configuration. Persist ASP.NET Core Data Protection keys across restarts. External [integrations](docs/integrations.md) are disabled by default.

## Quick start

Start the site, sign in as an administrator and verify that the application can reach its public URL. Open **SEO GEO Audit → Dashboard**, select a site and categories, then choose **Run audit**. **Refresh** reads stored data. Open a row in **History** to inspect results. To check a published document, open its **SEO GEO Audit** tab and choose **Audit this page**.

Dashboard starts with five categories. Select **Performance** and **GEO** to include all seven. For a useful comparison, repeat the same selection after publishing your changes. The [chart guide](docs/user-guide.md#reading-charts-and-rankings) explains how to read the counts and compare runs.

Review [health and coverage](docs/architecture.md#health-and-coverage) together. Investigate errors and skipped checks before interpreting failures. External service availability can affect coverage.

Use **Latest site audit** to group findings by problem, page, document type or template. You can filter findings and sort by priority, check ID, page URL or duration. **Export full audit** downloads the entire run in CSV, JSON or Markdown. Edit content in Umbraco and repeat the audit to verify your changes.

To accept a known issue, [ignore the finding](docs/user-guide.md#ignoring-a-known-failure) for a page, document type or site. History keeps the original evidence. Health v4 distinguishes accepted failures from verified fixes and possible site blockers from confirmed ones.

## Verification

```bash
dotnet test tests/Unit
dotnet test tests/Integration
npm ci
npx playwright install chromium
npx playwright test
```

Playwright uses the integration host in `tests/Integration/bin/Debug/net10.0` and Google Chrome on macOS when available. This host substitutes CMS services, authentication and storage. Complete the following checklist on the target test site.

## Acceptance checklist

1. [ ] Eight audit tables exist and the logs show no migration errors.
2. [ ] The registry contains 107 unique IDs in seven categories matching the [catalog](docs/checks.md).
3. [ ] Dashboard, History, Integrations Analytics, Settings and the document widget load without JavaScript errors.
4. [ ] A manual run finishes and its summary agrees with History.
5. [ ] A page audit returns the correct document ID, URL and culture. A comparison identifies a resolved issue after editing.
6. [ ] Verify that recommendations are visible and an audit leaves content, media and site files unchanged.
7. [ ] Verify all five policies, denial of unauthorized actions and OAuth access when configured.
8. [ ] Compare check IDs, priorities and resolution groups across CSV, JSON and Markdown exports of the same run.
9. [ ] Settings survive a restart. Invalid cron expressions and thresholds are rejected.
10. [ ] Scheduled runs record the expected UTC time and `Scheduled` trigger.
11. [ ] Verify authenticated reads of `GET /umbraco/management/api/v1/seogeoaudit/health` and `GET /umbraco/management/api/v1/seogeoaudit/runs?pageSize=1`.
12. [ ] Verify two roots, their domains, language variants and page URLs on a multisite installation.
13. [ ] Confirm that a page audit leaves the last completed site audit on the Dashboard.
14. [ ] Check P1, P2, P3 and recommendation totals against filtered failures and check errors separately. Verify a no-data state.
15. [ ] Confirm a mapped title finding routes to Fix in Umbraco and an unconfirmed field routes to Developer. Check that Copy task excludes private data.
16. [ ] Check the page limit, cancellation and recovery on the test site. Confirm diagnostics and a saved report survive a restart.
17. [ ] Verify disabled integrations require no credentials. For enabled providers confirm connection status and the latest timestamps in Analytics.

## Reporting issues

Use the [issue tracker](https://github.com/meresoft-dev/Meresoft.Umbraco.SeoGeoAudit/issues). Include the Umbraco and package versions and the plugin health from **Settings**. Leave out keys, tokens and private URLs.

## License

[MIT](LICENSE). Made by [Meresoft](https://meresoft.com/). See also [Meresoft Banners](https://github.com/Alex-Shturman/Meresoft.Umbraco.Banners), a free banner manager for Umbraco 17.
