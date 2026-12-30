# Testing with Umbraco 17 and SQL Server

## Fast tests

Use Bash from the repository root with .NET 10 SDK, Node.js 24.13+ and npm 11+ for the Umbraco 17.9.0 types.

```bash
npm ci
npm run build:backoffice
dotnet test tests/Unit
dotnet test tests/Integration
npx playwright test
```

The default suite excludes `tests/E2E/real`. It uses EF InMemory and CMS substitutes. Install Playwright Chromium or use Google Chrome on macOS.

EF InMemory accepts queries that SQL Server may reject. To run the report, comparison and grouping tests on SQL Server as well, set `SEOGEO_SQLSERVER` to a [disposable server](#isolated-sql-server). Without it these tests are skipped. Each test creates a database named `SeoGeoTest_<guid>` with the production migrations and drops only that database.

```bash
SEOGEO_SQLSERVER="$SEOGEO_TEST_SQLSERVER" dotnet test tests/Integration
```

### Verify an upgrade from the released schema

Set `SEOGEO_SQLSERVER` as above and run `dotnet test tests/Integration --filter FullyQualifiedName~UpgradeHistoryTests`. The test stops at `IgnoreRules`, inserts an existing rule and resumes from that state. It expects exactly one migration, `IgnoreRuleHistory`, and zero steps on restart. It also checks that the rule, earlier scores, settings, snapshots and legacy logs survive. Run `dotnet test tests/Unit --filter FullyQualifiedName~MigrationPlanTests` to check that upgrades do not grant administrator access again.

## Continuous integration

`.github/workflows/ci.yml` runs for every pull request and for `main`. It restores the exact versions from the lock files, fails on known vulnerabilities, builds the solution without warnings, runs the unit, integration (with a disposable SQL Server) and browser tests, compares the check catalog with the code and keeps the built package for seven days. It uses no secrets. `tests/RealHost`, `tests/E2E/real` and `tests/Load` are only compiled there.

After changing a NuGet reference run `dotnet restore --force-evaluate` and commit the changed `packages.lock.json` files. Dependabot proposes updates once a week. It does not always update the lock files of projects that use the changed one. If the restore step of its pull request fails with NU1004, make the same change by hand. The lowest supported versions of Umbraco and AngleSharp are raised by hand only.

## Publish a release

`.github/workflows/release.yml` publishes the package to nuget.org when a tag such as `v1.0.0` arrives. The tag must be on `main`, match `Version` in the project file and point to a commit whose CI run succeeded. Publishing uses NuGet Trusted Publishing, so the repository stores no key.

Before the first release create the GitHub environment `nuget` with a required reviewer and allow only `v*` tags in it. Name the same environment in the Trusted Publishing policy on nuget.org. Without this protection anyone who can write to the repository could publish a package. Add a ruleset that limits who can create `v*` tags.

## Verify the documentation

Run from the repository root. The generator resolves the production registry and checks the assembly for unexpected handlers, missing evaluation rules, duplicate IDs, priorities and routing coverage. It prints Markdown to standard output. Review the diff before replacing the catalog when a rule changes.

```bash
set -euo pipefail
dotnet build tools/GenerateChecksDoc
out="$(mktemp -d)"
dotnet run --project tools/GenerateChecksDoc --no-build > "$out/checks.md"
test "$(grep -cE '^### [a-z]' "$out/checks.md")" -eq 107
diff -u docs/checks.md "$out/checks.md"
test "$(grep -cE '^[0-9]+\. \[ \]' README.md)" -ge 12
```

The check metadata comes from the assembly. Decision text is maintained in the generator and needs review whenever a check implementation changes. Use the [acceptance checklist](../README.md#acceptance-checklist) for user-facing behavior.

## Choose a test environment

For an Umbraco site that already runs on this computer go directly to [the local site](#t34-on-an-existing-local-site). Keep its site, catalog and credentials intact. The following generic fixture instructions describe a different environment and are unnecessary for that installation.

## Isolated SQL Server

Use a dedicated SQL Server with permission to manage test databases. The following example is for initial provisioning only. Docker Desktop on Apple Silicon needs amd64 support. Choose an unused name and port. Keep credentials outside the repository and disable shell tracing.

```bash
set +x
export MSSQL_SA_PASSWORD="Db1!$(openssl rand -hex 18)"
docker run -d --name seo-test-sql --platform linux/amd64 \
  -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD \
  -p 127.0.0.1:14339:1433 -v seo-test-db:/var/opt/mssql mcr.microsoft.com/mssql/server:latest
export SEOGEO_TEST_SQLSERVER="Server=127.0.0.1,14339;User ID=sa;Password=$MSSQL_SA_PASSWORD;Encrypt=True;TrustServerCertificate=True"
unset MSSQL_SA_PASSWORD
export SEOGEO_TEST_ADMIN=admin@example.test
export SEOGEO_TEST_EDITOR=editor@example.test
export SEOGEO_TEST_PASSWORD="Test1!$(openssl rand -hex 18)"
```

Wait for SQL Server. Both temporary accounts use the test password. Never use production credentials. HTTP is restricted to IPv4 loopback and the audit client exception applies only to the exact fixture origin. Use an isolated machine.

## Live checks

```bash
dotnet test tests/RealHost -l "console;verbosity=detailed"
```

Use the existing running fixture. Set `SEOGEO_REAL_RUNNING=1`, `SEOGEO_TEST_KEEP=1`, the saved `SEOGEO_TEST_HOME`, `SEOGEO_TEST_URL`, `SEOGEO_TEST_CATALOG` and `SEOGEO_TEST_LAUNCH_AGENT` alongside SQL and login variables. RealHost verifies the previous schema's control report, migrations, 107 checks, three documents, two roots, English and French variants, templates and media. Playwright signs in, checks title results, CSV, role restrictions and all five modules. A restart must preserve the report and six rows.

Missing SQL configuration, an empty crawl or an unavailable browser fails verification. For a separate browser run, use the same running fixture URL.

```bash
npx playwright test -c tests/E2E/real/playwright.config.ts
```

## Inspect and reuse the fixture

```bash
export SEOGEO_TEST_KEEP=1
export SEOGEO_REAL_RUNNING=1
: "${SEOGEO_TEST_HOME:?Set the existing fixture directory}"
: "${SEOGEO_TEST_URL:?Set the running fixture URL}"
```

Keep the directory, environment variables and catalog name in a secure location. After `SEOGEO_READY`, sign in at `/umbraco/` and open SEO GEO Audit. Reuse the saved catalog, directory, port and SQL Server. Start the existing Docker container with `docker start <name>` if needed.

## Cleanup

Keep the running site and database for inspection. After interruption, check the test log for temporary resources. Before manual removal of any disposable fixture, stop it and verify the exact server, catalog and directory. Never delete by prefix. Stopping a container preserves its volume.

## Verify a published build without Node.js

For a dedicated publish test only, set SQL and user variables on the build machine. Keep publication files and test data outside the repository. Use a vacant local port.

```bash
export SEOGEO_TEST_HOME="$(mktemp -d)"
export SEOGEO_TEST_URL=http://127.0.0.1:51875
dotnet publish tests/UmbracoHost -c Release -o "$SEOGEO_TEST_HOME"
dotnet "$SEOGEO_TEST_HOME/UmbracoHost.dll"
```

After `SEOGEO_READY`, use the same credentials and connection variables in a separate build shell.

```bash
SEOGEO_TEST_URL=http://127.0.0.1:51875 SEOGEO_REAL_RUNNING=1 \
  npx playwright test -c tests/E2E/real/playwright.config.ts
```

## T34 on an existing local site

This profile is selected by the exact loopback URL below. Use the dedicated Docker SQL Server of that site on 127.0.0.1 with its published port. Set `SEOGEO_TEST_CATALOG` to the catalog of the site. Its name must end with `Preview`, so a production database is never selected by mistake. Supply the connection string and admin login variables from the local preview environment. Do not copy secrets into test files. Run when no other site audit is active. The test briefly restarts the existing macOS launch agent and the browser scenario adds a site audit and a document audit to history.

```bash
set -euo pipefail
binding=$(docker port seogeo-umbraco17-sql 1433/tcp)
[[ "$binding" == 127.0.0.1:* ]]
export SEOGEO_PREVIEW_SQL_PORT="${binding##*:}"
export SEOGEO_TEST_URL=http://127.0.0.1:51874
export SEOGEO_REAL_RUNNING=1 SEOGEO_TEST_KEEP=1
export SEOGEO_TEST_LAUNCH_AGENT="gui/$(id -u)/local.meresoft.<site>"
: "${SEOGEO_TEST_CATALOG:?Set the catalog of the local site}"
: "${SEOGEO_TEST_SQLSERVER:?Missing local SQL connection string}"
: "${SEOGEO_TEST_ADMIN:?Missing backoffice login}"
: "${SEOGEO_TEST_PASSWORD:?Missing backoffice password}"
dotnet test tests/RealHost
npx playwright test --config tests/E2E/real/playwright.config.ts
```

The existing-site SQL test replays ten SQL migrations through `IgnoreRules` under unique table names inside a rolled-back transaction. It inserts a legacy report after InitialCreate and checks it after the upgrade. Use the [upgrade integration test](#verify-an-upgrade-from-the-released-schema) for the later restoration columns. The existing Umbraco installation already has the latest schema, so its migration tracking key is left alone. A persisted site report and versioned snapshot must survive a restart. Separate tests exercise a two-process lease, stale run recovery and batched retention. The browser test uses the local administrator. Access restrictions and multiple sites are covered by the integration tests with simulated identities and trees.

## Synthetic load

Use a separate shell without site credentials. No installed Umbraco site, external API or SQL login is required for this step. Keep the computer awake for both passes. A 10,000-page pass takes at least several minutes with the HTTP limiter enabled.

```bash
set -euo pipefail
for size in 100 1000 10000; do
  dotnet run --project tests/Load -c Release -- --pages "$size"
done
```

Reports are measured separately on SQL Server. The command generates two runs with the given number of rows in a temporary database.

```bash
SEOGEO_SQLSERVER="$SEOGEO_TEST_SQLSERVER" dotnet run --project tests/Load -c Release -- --report-rows 1000000
```

`--full-audit` runs every check that needs no external provider and writes the results to a temporary database on the same server.

```bash
SEOGEO_SQLSERVER="$SEOGEO_TEST_SQLSERVER" dotnet run --project tests/Load -c Release -- --full-audit 1000
```

Each size of the first command produces two JSON lines and a final confirmation after a deliberate cancellation. A nonzero exit, missing confirmation or incomplete pair of measurements is a failure. See [measurements and limitations](performance.md).

To time one page audit against a loopback site with a large sitemap, pass the number of URLs, the page size in KiB and the words of unique text per page:

```bash
dotnet run --project tests/Load -c Release -- --page-audit 2073 40 100
```

The probe prints the time until the first results and until the end, GET and HEAD counts, the audit outcome hash and every check that took at least 500 ms. Equal hashes for equal arguments mean that the audit results did not change.
