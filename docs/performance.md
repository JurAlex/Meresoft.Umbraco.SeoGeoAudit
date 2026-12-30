# Load measurements and limits

[Testing instructions](testing.md#synthetic-load) · [Engine settings](configuration.md#scheduling-execution-and-storage) · [Large reports](#large-reports) · [Latest measurements](#measurements-with-streaming-reports-on-december-29-2026)

Use these measurements to understand request counts and the cost of the five-check test workload. For capacity planning, time a representative audit of your own site with the intended categories, languages and provider settings. The p95 column measures local page handling time in milliseconds. It excludes time waiting for the audit request limiter. Peak RSS covers the test process including its local server and database.

Protocol fixed before measurement. macOS 26.6.2, .NET SDK 10.0.403, Release, workstation GC. One fresh process per size, one Kestrel loopback origin with deterministic en-US documents, no public network or credentials. EF Core SQLite 10.0.12 in memory uses TEXT for SQL Server nvarchar(max). The CMS tree and PageSpeed responses are simulated. Cold means the first audit after host and schema setup. Warm repeats in the same process with fresh per-audit caches. Four workers, four HTTP slots per host, 25 ms target start spacing, 500 result write limit, 10,000 page ceiling and five PSI pages. Cache ceilings in MiB: response 32, PSI 4, maps 8, duplicate indexes 128. Measure audit wall time, nearest-rank p95 of server page handling, process peak working set, physical HTTP requests, SQL commands during audit, errors and UTF-8 JSON export bytes. Export and verification are outside audit timing.

RSS is sampled every 50 ms during the audit because the native peak counter returned zero on macOS. Runs select sitemap existence and validity, page title, H1 and LCP. The PSI substitute returns desktop and mobile metrics for five pages. A separate two-page cap probe, deliberate cancellation, stale heartbeat recovery and cleanup run after timing. The cancellation emits an expected audit failure log.

## Concurrent requests at cache capacity

Reproduce without a network connection after restoring dependencies:

```bash
dotnet run --project tests/Load -c Release -- --probe-cache
```

The probe calls the production AuditRunCache with a counting transport. The first request waits for the second caller to join before returning a successful two-byte body. With the same URL, method, culture and redirect mode both callers should share one in-flight request. Before the fix, the empty-cache control recorded one transport request. After a successful seed response filled the 32 MiB cache, two concurrent callers caused two transport requests. Exit code 1.

The former semaphore in `Engine/AuditRunCache.cs` serialized loads. If the bounded cache rejected an entry before compaction, the waiting caller had to fetch it again. The revised implementation shares the active load by key independently of cache admission. It removes the pending entry on completion, failure or cancellation. A caller may cancel its own wait. If the initiating caller cancels, other callers can retry with their own tokens. Size limits are unchanged. A later request may still fetch an uncached or evicted resource.

After the fix, both probe cases recorded one transport request each (exit code 0). Three unit tests cover rejected admission with a cancelled waiter, cancellation of the initiating caller and retry after a shared failure.

## Regression scope

The plugin build completed with zero warnings and errors. The December 27 pre-load checks passed 350 unit tests, 82 integration tests, six component browser scenarios, three SQL Server tests and one live Chrome scenario. An existing local site ran 589 results with 145 findings and no check execution errors. The synthetic timing workload exercises five checks. It does not estimate full 97-check runtime on production content. The warm process includes the previous SQLite report and mock call history. Its RSS cannot be attributed solely to the plugin or interpreted as evidence of a memory leak.

## Measurements on December 27, 2026

| Pages | Pass | Seconds | p95 ms | Peak RSS MiB | HTTP | Sitemap | Peak HTTP concurrency | SQL | JSON bytes | Results | Check errors |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | cold | 2.82 | 1.1434 | 199.2 | 101 | 1 | 2 | 608 | 160243 | 302 | 0 |
| 100 | warm | 2.55 | 0.168 | 214.7 | 101 | 1 | 1 | 608 | 160242 | 302 | 0 |
| 1000 | cold | 25.56 | 0.2197 | 232.8 | 1001 | 1 | 2 | 6015 | 1571446 | 3002 | 0 |
| 1000 | warm | 25.15 | 0.1752 | 217.0 | 1001 | 1 | 1 | 6015 | 1571446 | 3002 | 0 |
| 10000 | cold | 251.69 | 0.1766 | 486.2 | 10007 | 1 | 2 | 60082 | 15737333 | 30002 | 0 |

Both smaller sizes passed all checks, including cancellation, cleanup and recovery. The cold 10,000-page pass produced all expected unique rows but fetched pages 7867, 8266, 8665, 9064, 9463 and 9862 twice each. All other pages were fetched once. The warm 10,000-page pass was stopped at the owner's request before completion. No warm result or final lifecycle checks for that size are claimed. These results blocked release on December 27.

## Measurements after the cache fix on December 28, 2026

The same load protocol was used. The plugin and backoffice built successfully. All 353 unit tests, 82 integration tests, six component browser scenarios, three SQL Server tests and one live browser scenario passed. The local site returned 589 results, 145 findings and zero execution errors. The test profile verifies the loopback port published by the existing Docker SQL Server container and the preview catalog. npm ci reported an engine warning for the backoffice package (Node 22.23.2 and npm 10.9.8 installed, Node 24.13+ and npm 11+ requested).

| Pages | Pass | Seconds | p95 ms | Peak RSS MiB | HTTP | Sitemap | Peak HTTP concurrency | SQL | JSON bytes | Results | Check errors |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | cold | 2.82 | 0.491 | 199.6 | 101 | 1 | 2 | 608 | 160244 | 302 | 0 |
| 100 | warm | 2.57 | 0.1666 | 214.3 | 101 | 1 | 1 | 608 | 160241 | 302 | 0 |
| 1000 | cold | 25.44 | 0.156 | 235.7 | 1001 | 1 | 2 | 6015 | 1571448 | 3002 | 0 |
| 1000 | warm | 25.09 | 0.159 | 249.7 | 1001 | 1 | 1 | 6015 | 1571446 | 3002 | 0 |
| 10000 | cold | 251.12 | 0.155 | 486.7 | 10001 | 1 | 2 | 60082 | 15737332 | 30002 | 0 |
| 10000 | warm | 255.19 | 0.1593 | 611.9 | 10001 | 1 | 1 | 60082 | 15737328 | 30002 | 0 |

All six passes fetched each page once and the sitemap once. The cold 10,000-page pass used six fewer requests than on December 27, with the same result and SQL counts. The warm pass took 4.07 seconds longer than the new cold pass and had higher process RSS. Neither measurement establishes a speed improvement. No duplicate or missing result keys were detected. Page limits, cancellation, recovery and retention passed at all three sizes.

## Page audit on a large sitemap, December 29, 2026

One `AuditPageAsync` call against a loopback site whose pages answer in 10 ms. The CMS tree and router are simulated, so CMS routing time in `tech.sitemap.consistency` is not covered. See [the command](testing.md#synthetic-load). The six configurations ran at the same time in separate processes, before and after the change.

| URLs | Page KiB | Unique words | Seconds before | After | HTTP before | After |
|---:|---:|---:|---:|---:|---:|---:|
| 500 | 8 | 100 | 26.8 | 26.6 | 1005 | 1005 |
| 500 | 100 | 100 | 39.7 | 26.6 | 1509 | 1007 |
| 500 | 8 | 1500 | 27.7 | 26.7 | 1005 | 1005 |
| 2073 | 8 | 100 | 163.0 | 108.4 | 6226 | 4152 |
| 2073 | 40 | 100 | 163.0 | 108.4 | 6230 | 4154 |
| 2073 | 40 | 400 | 185.4 | 108.3 | 7088 | 4153 |

The audit made three passes over the sitemap of about 54 seconds each: GET for `tech.sitemap.index-bloat`, HEAD for `tech.http.status-4xx` and `tech.http.status-5xx`, and GET again for the duplicate index because the pages did not fit in the 32 MiB response cache. In the rows with 1500 and 400 unique words the duplicate index exceeds 128 MiB, and each of three checks rebuilt it up to the limit. All other checks together took less than a second.

After the change the indexability check runs last and uses the robots metadata recorded while the index was built, and the run remembers an oversized index. Statuses, messages, details and scores were identical for each configuration. The remaining time is one GET and one HEAD per URL at the 25 ms spacing. Running checks in parallel would not shorten it while pages answer faster than that.

### Two stages

The probe then used `POST /page/{id}?background=true`, as the document widget does. Outcome hashes were the same as before.

| URLs | Page KiB | Unique words | First results, seconds | Results | HTTP | Complete audit, seconds | HTTP |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 500 | 100 | 100 | 0.6 | 76 of 89 | 11 | 26.0 | 1007 |
| 2073 | 40 | 100 | 0.6 | 76 of 89 | 11 | 106.7 | 4154 |
| 2073 | 40 | 400 | 0.6 | 76 of 89 | 11 | 106.8 | 4153 |

The time to the first results does not depend on the size of the sitemap. On a real site it also includes images, linked language versions and Search Console requests of the page.

## Measurements with streaming reports on December 29, 2026

The same protocol after reports became streams and results started to keep the document type and template. The JSON export is larger for that reason. Other work, including builds and tests, ran on the machine during part of the 10,000-page run.

| Pages | Pass | Seconds | p95 ms | Peak RSS MiB | HTTP | Sitemap | Peak HTTP concurrency | SQL | JSON bytes | Results | Check errors |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | cold | 2.86 | 0.5797 | 200.5 | 102 | 1 | 2 | 608 | 178582 | 302 | 0 |
| 100 | warm | 2.60 | 0.1794 | 214.8 | 102 | 1 | 1 | 608 | 178582 | 302 | 0 |
| 10000 | cold | 253.05 | 0.2071 | 445.8 | 10002 | 1 | 2 | 60082 | 17537680 | 30002 | 0 |
| 10000 | warm | 250.01 | 0.1711 | 559.5 | 10002 | 1 | 1 | 60082 | 17537669 | 30002 | 0 |

The additional request reads robots.txt, which the score uses to recognize a site closed to search. The audit time and the number of SQL commands did not change. All checks of limits, cancellation, recovery and retention passed.

## Every check on SQL Server, December 30, 2026

`--full-audit` runs every check that needs no external provider, 90 at the time, against loopback pages and SQL Server 2022 in Docker. See [the command](testing.md#synthetic-load). The machine also ran builds and tests during the two larger audits.

| Pages | Seconds | HTTP | Peak RSS MiB | Results | Check errors | Duplicate rows |
|---:|---:|---:|---:|---:|---:|---:|
| 100 | 12.9 | | | 7,020 | 0 | 0 |
| 1,000 | 168.6 | 6,024 | 353 | 70,020 | 0 | 0 |
| 10,000 | 1,599.3 | 52,145 | 1,670 | 700,020 | 30,003 | 0 |

At 10,000 pages the texts did not fit in the 128 MiB of the duplicate index, and the checks of unique titles, unique descriptions and similar texts failed on every page. Titles and descriptions no longer depend on the texts. Three checks that read every sitemap address, `tech.http.status-4xx`, `tech.http.status-5xx` and `tech.sitemap.index-bloat`, reached the five-minute limit of one check. Raise `Engine.CheckTimeoutMinutes` for sites of this size.

The 10,000-page audit was repeated after that change and with the new link and address checks, 98 checks in total. Other work ran on the machine again.

| Pages | Seconds | HTTP | Peak RSS MiB | Results | Check errors | Duplicate rows |
|---:|---:|---:|---:|---:|---:|---:|
| 10,000 | 1,848.6 | 63,431 | 2,469 | 720,026 | 10,004 | 0 |

`content.duplicate` ended with an error on all 10,000 pages. The other four errors are the same three sitemap checks and `onpage.title.unique` on one page. All four reached the five-minute limit. The first pages wait until every page is read for the comparison, which took almost five minutes, so a higher `Engine.CheckTimeoutMinutes` helps here too. Plan for about 2.5 GB of memory at this size.

## Large reports

Measured on December 29, 2026 with SQL Server 2022 in a Docker container limited to 6 GB on Apple Silicon (x64 emulation), .NET 10, Release. Two generated runs of the same size are compared. Every tenth check fails and a finding holds from 1 to 50 affected elements. The client reads responses over loopback. Heap growth is the largest managed heap size seen during the request minus the size before it, sampled every 20 ms. Each step ran once, so treat differences of a few tens of percent as noise.

```bash
export SEOGEO_SQLSERVER="Server=...;User ID=...;Password=...;TrustServerCertificate=True"
dotnet run --project tests/Load -c Release -- --report-rows 1000000
```

| Step | 100,000 rows per run | Heap growth MiB | 1,000,000 rows per run | Heap growth MiB |
|---|---:|---:|---:|---:|
| CSV export | 1.77 s, 19.9 MiB | 22.1 | 22.31 s, 201.2 MiB | 20.6 |
| JSON export | 2.25 s, 80.4 MiB | 16.6 | 24.57 s, 805.9 MiB | 18.3 |
| Markdown export | 1.13 s, 11.0 MiB | 11.8 | 15.53 s, 110.2 MiB | 44.6 |
| Run comparison, first page | 0.92 s | | 11.97 s | 2.0 |
| Run comparison, last page | 0.85 s | | 12.54 s | 0.6 |
| Findings by problem | 0.22 s | | 0.55 s | 2.0 |
| Pages of one problem | 0.04 s | | 0.14 s | 0.7 |

A report ten times larger takes about ten times longer to export while memory stays under 50 MiB. No connection to the database is held while a part is being sent to a slow client.

Comparison of two runs of one million rows takes about 12 seconds because the database has to match every result of both runs. No index was added for it: the existing index on run, check and ID already limits the read to the two runs, all their rows take part in the totals, and a wider index would slow down every audit write. An audit of 10,000 pages stores about 750,000 rows, so a comparison of such runs should stay within the default 30-second command timeout on similar hardware. A slower or busy server may need longer.

These figures describe the reports only. The generated rows have uniform text lengths and no concurrent users.

## Release candidate protocol for Health v4

Run the five-check baseline as described above, then repeat each size with
`dotnet run --project tests/Load -c Release -- --scenario full --pages N`.
Use a fresh process for each size. Keep the two passes in the same process, with a new run cache on each pass. The full scenario uses a temporary SQLite database to keep the reports off the managed heap. It allows 20 minutes per check for sitemap-wide requests and 90 minutes for the test process. No production site or provider account is used.

The full fixture selects the entire registry, including Performance and GEO. It has one root and one domain. Each of the 75 page checks must appear alongside 24 wider checks, giving 75N + 24 rows including inapplicable results. Each published page has a title, an H1, a self canonical, two references to a single missing URL and a redirect to page 2. The home menu repeats the redirect 500 times with distinct fragments. Expect N successful page statuses, titles and H1 checks, N broken-link findings, and N inapplicable thin-content checks under the contact profile. A skipped or inapplicable result must give a reason. Require zero execution errors, all 99 IDs, at most four concurrent requests, one redirect probe, two missing-target requests (HEAD then GET) and at most 5N + 30 requests in total. The five-check HTTP invariant does not apply here. The page limit, cancellation, stale run recovery and cleanup probes run after timing. Report export is measured separately.

### December 29, 2026 · local Health v4 measurements

| Scenario | Pages | Pass | Seconds | p95 ms | Peak RSS MiB | HTTP | SQL | Rows |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| Baseline | 100 | cold | 2.78 | 0.3349 | 194.4 | 102 | 608 | 302 |
| Baseline | 100 | warm | 2.61 | 0.2817 | 210.1 | 102 | 608 | 302 |
| Baseline | 1000 | cold | 25.46 | 0.1875 | 237.5 | 1002 | 6015 | 3002 |
| Baseline | 1000 | warm | 25.15 | 0.1557 | 268.8 | 1002 | 6015 | 3002 |
| Baseline | 10000 | cold | 251.26 | 0.1567 | 563.8 | 10002 | 60082 | 30002 |
| Baseline | 10000 | warm | 254.93 | 0.1584 | 665.5 | 10002 | 60082 | 30002 |
| Full | 100 | cold | 8.52 | 0.0445 | 242.6 | 308 | 15061 | 7524 |
| Full | 100 | warm | 7.83 | 0.0335 | 266.6 | 308 | 15061 | 7524 |

Each completed pass had zero execution errors. The full run returned 1,505 findings, 3,340 passes, 1,300 inapplicable results and 1,379 skips. Health was 77.45% on both passes. The shared missing target took two requests and the redirect one. Cache sharing, cancellation, limits, recovery and retention passed. A short debug pilot overlapped the beginning of the largest baseline. Testing stopped during the full 1,000-page case. The full 10,000-page case, separate page audit and million-row benchmark were not repeated for this revision.

### December 30, 2026 · resumed Health v4 measurements

The same Release configuration completed both 1,000-page passes. The 10,000-page cold pass produced all rows but failed its HTTP budget. This is a failed acceptance check. The harness stops at that assertion before starting the warm pass or the lifecycle probes at this size.

| Scenario | Pages | Pass | Seconds | p95 ms | Peak RSS MiB | HTTP | SQL | Rows |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| Full | 1000 | cold | 78.10 | 0.0385 | 473.3 | 3008 | 150211 | 75024 |
| Full | 1000 | warm | 78.61 | 0.0392 | 581.6 | 3008 | 150211 | 75024 |
| Full | 10000 | cold | 1362.38 | 0.0380 | 2518.6 | 50035 | 1501711 | 750024 |

The 1,000-page runs produced 15,005 findings, 33,040 passes, 13,000 inapplicable results and 13,979 skips each. Health was 77.25%. Limits, cancellation, recovery and retention passed. The larger run had 150,005 findings, 330,040 passes, 130,000 inapplicable results and 139,979 skips. Health was 77.23%. All three runs had zero execution errors, no missing skip reasons and the expected two requests to the missing target and one to the redirect.

The 10,000-page result exceeded the 50,030-request ceiling by five. Each successful cache entry charges at least 4 KiB. Even one entry per page exceeds the 32 MiB response budget at this size. Eviction and separate keys for HTTP method and redirect mode can therefore cause additional reads. The aggregate counts cannot attribute each excess request to a specific cause.

Reproduce the capacity edge case with `dotnet run --project tests/Load -c Release -- --probe-cache-sequential`. A successful seed fills the cache exactly. Two consecutive reads of a small page caused two transport requests (expected one, exit 1). The separate concurrent probe still passed with one request both before and after filling the cache.

With `--page-audit 2073 40 100`, 78 of 92 results were available after 0.5 s and eight requests. Completion took 108.1 s and 4,154 requests with no execution errors. The test router does not resolve sitemap entries, so the consistency finding is expected. A short build of the sequential probe overlapped this test.

The SQL Server probe used two generated reports of one million rows each. All export formats stayed within the 50 MiB managed heap growth budget. The figures below are individual runs using the sampling method in [Large reports](#large-reports).

| Operation | Seconds | Heap growth MiB |
|---|---:|---:|
| export csv | 18.99 | 22.4 |
| export json | 19.7 | 16.8 |
| export md | 12.23 | 43.1 |
| diff | 3.91 | 2.3 |
| diff last page | 5.12 | 0.6 |
| problems | 0.61 | 2.9 |
| problem pages | 0.13 | 0.7 |
