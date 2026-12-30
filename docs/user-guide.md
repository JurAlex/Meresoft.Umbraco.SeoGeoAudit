# Using SEO GEO Audit

[Home](../README.md) · [Check catalog](checks.md) · [Configuration](configuration.md) · [Integrations](integrations.md) · [API](api.md)

SEO checks look for obstacles to search engines finding and understanding your pages. GEO checks look for signals that make content easier to interpret and cite in generative search. The plugin measures observable signals. It cannot predict rankings or guarantee inclusion in generated answers. It records reports without editing content, publishing documents, deleting media or sending prompts to AI services.

## Your first audit

1. Sign in to the Umbraco backoffice and open **SEO GEO Audit → Dashboard**. If the section is missing, ask an administrator to check section access and [permissions](configuration.md#permissions).
2. In **Audit scope**, choose one site if several are available. Leave the initial categories selected for a baseline. To exercise all seven categories, also select **Performance** and **GEO**. Local checks in those categories still work without Google credentials.
3. Choose **Run audit**. Watch the page counters. **Stop audit** requests cancellation when available to the owner. Previously written batches can remain in History. Wait for a final status before starting another audit of the same site.
4. Check the report date, scope, coverage, errors and any truncation notice. Expand **SEO, GEO & categories** to find the weakest area. Select the failure count to open the corresponding results.
5. In **Latest site audit**, start with P1. Expand a row, follow its recommendation and confirm the change on the published URL. Run the same audit again and [compare the two reports](#history-and-comparisons).

**Refresh** reads stored data. Changing site or category updates the view and sets the scope for the next run. Selecting a category cannot create missing measurements. If the latest matching audit only covered some selected checks, run a new audit with the complete selection. Table filters affect displayed rows only.

## Which pages are included?

A site generally corresponds to one host and port. Several top-level content folders can belong to one site. Folders without a template can still contain eligible pages. Domain bindings with paths and explicit mappings can separate sites. See [site discovery](architecture.md#site-discovery) for exceptions.

The Dashboard crawls published language variants together. To audit one language across a site use the [API culture filter](api.md#start-a-run-and-read-results). A translation may have its own findings even when two variants share a URL. Excluded paths, excluded document types, missing templates, publication state and the page limit can all affect which pages appear.

**All sites** combines results available in the selected report. Check the site names and IDs above each chart. A combined view can include installation checks with no page or site. A site-specific view omits those checks. A folder count, a page count and a result count answer different questions.

## Scoring and coverage

Each executed check produces a result for a particular scope. Repeated failures on different pages count separately. A list of 107 registered checks can therefore produce thousands of results. A check that finds several bad images, links or headings on a page reports them in one result with a list of up to 50 elements.

| Result | Meaning | Health calculation | Next action |
|---|---|---|---|
| Passed | The measured condition was satisfied | Earns the full weight | Keep the result as a baseline |
| Failed | A measured condition was violated | Adds weight to the denominator only | Review the priority and recommendation |
| Skipped | The check did not apply or lacked data | Excluded | Read the reason, for example missing schema context or disabled PageSpeed |
| Ignored | A known failure accepted for this scope | Excluded from score and coverage | Review under **Ignored findings** |
| Not applicable | The check has no meaning for this page, for example title length without a title, or a check excluded by the [audit profile](configuration.md#audit-profiles) | Excluded, also from coverage | None. The missing title or H1 has its own finding |
| Error | The check could not finish | Excluded | Check diagnostics, network access and timeouts, then retry |

| Severity | Weight per assessed row | Failure priority | Suggested order |
|---|---:|---|---|
| Critical | 10 | P1 High | Investigate first, particularly indexing or access problems |
| Warning | 3 | P2 Medium | Address recurring quality and implementation problems |
| Info | 1 | P3 Low | Review opportunities in context |
| Recommendation | 0 | R | Optional advice. It never changes the score |

**Health v4** = 100 × sum of passed weights ÷ sum of passed and failed weights, limited to 30% when the site is closed to search.

**Coverage** = 100 × (passed + failed) ÷ (passed + failed + skipped + errors).

Both percentages round to two decimal places, with exact midpoint ties going to the even digit. Coverage counts results equally. Checks excluded from the run produce no row and do not reduce coverage. A truncated crawl can still show 100% coverage of the rows it produced. Check page totals separately.

**Worked example.** Suppose a report has two Critical passes, one Warning failure, one Info pass, one skip and one error. It earns 21 of 24 points. Health is **87.50%** and coverage is **66.67%** (four of six rows assessed). Resolving the warning raises health to 100% if everything else stays the same. Coverage remains 66.67% until more checks can be assessed.

**Limit of 30%.** The overall, SEO and GEO scores cannot exceed 30% while a site is closed to search engines as a whole. The reason appears next to the score:

- no audited page returned a successful response
- robots.txt disallows the whole site for all crawlers on every domain of the site and admits no major search engine
- every page in a complete crawl has noindex

Version 4 shows a **Possible blocker** without a score cap when the page limit, culture filter, missing pages or unknown responses prevent confirmation. A verified robots ban on every domain can still cap the score independently of page responses. Earlier reports retain their original decisions.

Category scores are not limited. In a report on several sites the limit applies to each closed site, and to the combined score only when all of them are closed. The page conditions need at least one selected check that reads pages. Single-document audits have no limit.

**Recommendations.** Title and description length, FAQ blocks, question headings, both llms.txt checks, data-backed quotes, structured summaries and topic depth are advice. They count in coverage, have their own section and total, and add nothing to the score. Unused media is a CMS diagnostic. It is labeled in the same section, has its own section in the Markdown export and also carries no weight.

- With no assessed rows the interface shows **No data**. A measured 0% means every assessed row failed. An empty scope has zero coverage.
- Overall health uses all selected rows. Each category and each topic uses its own subset and denominator. An **AppliesTo** value of **Both** contributes once overall and once in each topic. A Geo category filter and the GEO topic score are different. A Technical check tagged Geo can still contribute when the Geo category is disabled.
- Score version 1 used an unweighted pass count over all results. Version 2 gave weight to the current recommendations, counted dependent checks as failures and had no 30% limit. Version 4 distinguishes ignored findings and possible site blockers. Stored reports keep their version and value. The first v3 result can differ from v2 without any change to the site, so compare like versions. Duration, priority labels, assigned section, traffic volume, clicks and the number of items inside a failure message add no extra weight.
- [Every check](checks.md) lists its scope, category, severity, applicability, failure priority, possible destination, decision rule and recommendation. [Thresholds](configuration.md#evaluation-thresholds) lists the adjustable limits. Other cutoffs are fixed.

## Reading charts and rankings

**Health trend** shows scores over time. **Failed checks by priority** separates P1, P2 and P3. Recommendations have no chart. Read the number above a bar or expand **View counts by date** to inspect exact values and check errors. Zero means no failures at that priority in an assessed run. A dash indicates missing assessment. Check each site's chart before acting on a combined total.

**Why can the total increase after a fix?** A missing description produces one failure. Its length and uniqueness checks are not applicable. When you publish a suitable description, those checks can run too. The next report can therefore show fewer failures and more assessed checks. Use **History** to verify which findings changed.

The Dashboard uses up to 30 matching completed site audits. A displayed change uses an earlier comparable audit in that window. Different check selections, languages, site scopes or assessment counts can remove the comparison. Even equal counts can cover different URLs. Open History for the exact runs. Single-document audits do not replace the latest site audit.

The two rankings show up to ten most frequent failed checks and ten page URLs with the most failures. Select a check or URL to narrow the results. A shared template fault can produce many rows. Investigate it once and verify several pages after the change.

## Working through findings

**Latest site audit** opens **By problem**: one row for each check with findings, the number of affected pages and the likely cause. Expand a row to see document types, templates and pages. **Show only these pages** narrows the list to one template.

| Likely cause | Where to look first |
|---|---|
| Template | The named template. Nearly all of its checked pages have the problem. |
| Shared layout | The layout or partial view used by all affected templates. |
| Individual pages | The content of the listed pages. |

The cause is a hint based on page counts. Reports saved before template tracking was introduced have no template data and show no cause.

**All findings** lists every result separately. It initially shows Failed + Error. Select a priority, status, severity, category or check and enter a URL fragment. Filters combine. Use **Reset filters** to recover hidden rows. Sort by priority, check ID, page URL or duration and switch direction. Each section has its own pages of up to 20 results. Expand a row for observed behavior, affected elements and guidance.

| Section | Who should act | What to do |
|---|---|---|
| Fix in Umbraco | Editor with document access | Follow the document link when available. Choose the stated culture and field, edit, publish, and audit again. |
| Developer | Developer or site owner | Inspect the supplied URL or installation, template, rendering, routing, metadata or provider configuration. Use **Copy task** to copy general instructions. |
| Recommendations | Editor or developer | Apply where the advice suits the page. Rows labeled CMS diagnostic concern the CMS and not the public site. The score stays the same. |
| Check errors | Site operator | Resolve the measurement problem before deciding whether the page needs changes. |

The report can route title, description, image alt, link, heading, body, author, date, Open Graph, contact and structured data findings to an editor. Choose **Open field** to open the audited document variant. The plugin scrolls to the field when the editor has rendered it. If the property is on another tab, open the tab and use the displayed alias. Without edit access the report routes the finding to Developer. No content is changed automatically. The audit needs evidence that the field drives the output. A missing binding sends even a short title to Developer. See [field mappings](configuration.md#editor-field-mappings). **Copy task** copies catalog text and priority to the clipboard. It omits original messages, URLs and document values. Supply any necessary context separately to authorized recipients.

**Example.** A title of 43 characters fails the default 50–60 range. If the reported alias is metaTitle, edit that field in the indicated language, publish and check the rendered title. A template may add a brand suffix. Confirm the final title length and uniqueness, then repeat the site crawl to update the Dashboard.

**Broken pages and links.** A page that does not open is reported once, by its own **Page response** finding. Links, sitemap entries and canonical URLs that lead to it do not repeat the problem. **Broken internal links** lists other addresses on the same host that fail, up to 50 per page. The audit requests every such address once, so a site with many different links takes longer: about 25 seconds for each 1,000 addresses. When three quarters of the [audit time](configuration.md#scheduling-execution-and-storage) have passed, no new addresses are requested and the remaining pages show the check as Skipped. Increase the audit time for such a site.

## Checking one document

Open a published document in **Content**, select the correct language and open **SEO GEO Audit**. Select **Audit mode**, then **Audit this page**.

- **Quick** runs 64 page checks. It skips site-wide checks, broken-link scans, Open Graph image requests, duplicate comparisons, topic depth, Business Profile and PageSpeed Insights. Use it after an edit.
- **Complete** is the default. It includes site and domain context and the slower checks. Use it for a full review.

Each mode has its own recent page history. Coverage is the share of selected checks with a usable outcome. A Quick score of 100% says nothing about excluded checks. Compare scores within the same mode.

In Complete mode, findings about the page itself appear first. Checks of links, the whole sitemap and PageSpeed Insights continue in the background, and on a large site they can take minutes. A progress bar counts the finished checks. It can stay still while a check reads the sitemap. The score appears when they finish. **Cancel audit** stops the rest and keeps the findings that are already saved, without a score. You can edit the page or leave it meanwhile. Starting an audit of another page on the same site cancels your unfinished one. Then review **Page health**, priority totals and expanded findings. Select a priority to narrow the list. **Page history** lets you revisit recent document audits for the selected mode and variant. The endpoint looks up to 20 recent matching runs. Newly edited unpublished text may differ from the public response.

A Complete document audit evaluates 97 built-in checks, including shared origin and language checks. It can therefore fetch robots.txt, a sitemap or other pages for duplicate detection. Its score can differ from a page-only breakdown within a full run. Use a full site audit to confirm a site-wide fix.

## History and comparisons

1. In **History**, filter by site, status and start date range. **Running** is in progress. **Completed** can contain failed checks. **Failed** means the run itself failed. **Cancelled** means it was stopped.
2. Select **Use as baseline** on the earlier run, then **Details** on the later run. Compare new, persistent and resolved failures. **Clear comparison** returns to the ordinary view.
3. Match site, language, categories, score version and page coverage. If History warns that settings differ or are unknown, review profile changes, exclusions and accepted findings before interpreting the score change. For a fresh baseline, run the same scope twice with the same settings. Only Failed → Passed is resolved. A repeated failure persists. Errors and skips leave it unverified. Missing rows are out of scope and excluded checks are no longer applicable. A new failure is a regression only after a pass. Other new failures appear without a baseline.

**Export full audit** downloads the entire stored run, including rows outside the visible filters. This can include other sites in a global run. Choose CSV for spreadsheets, JSON for processing or Markdown for a readable handoff. A download that ends with an error is incomplete. Repeat it. Keep exports private because URLs, messages and provider evidence can contain site data.

## Analytics and operations

- Open **Integrations Analytics**, select a site and check the timestamp on each panel. Panels may come from different audits. See [provider metrics](integrations.md#integrations-analytics).
- Open **Settings** for thresholds, scope, scheduling, storage, field mappings, audit profiles and Google connections. Use [the configuration guide](configuration.md) before changing global values.
- Use **Refresh diagnostics** to check plugin health independently of the website's SEO score. See [troubleshooting](configuration.md#diagnostics-and-troubleshooting).

### Organizing the review

On Dashboard or in History, choose **By page**, **By document type** or **By template**. A page URL with three failed checks contributes one page and three findings. Unassigned includes results without the selected metadata. Click a group to review its findings. Use Reset filters to clear the selection. **By problem** suggests a possible cause from the distribution of failures. Verify it before editing a shared template. Export always downloads the full run across all groups.

**GEO Readiness** summarizes weighted checks relevant to generative search, including shared SEO checks. It does not measure mentions, citations or visibility in generative models. Experimental GEO recommendations appear as a separate count of zero-weight Geo findings. A profile that promotes a recommendation to a weighted severity makes it part of the score.

### Ignoring a known failure

With Read and Run permissions, open a failed finding and choose **Ignore this finding**. Select the page, its document type or the site. Enter a reason and optionally the last UTC date the rule should apply. Choose **Ignore**.

The check still runs. A matching failure is shown under **All findings → Status → Ignored** and under **Ignored failures** on the document. Its original evidence is retained. It contributes no weight, coverage or active finding. Passed checks and execution errors remain visible. Confirmed site blockers still limit scores. Earlier reports do not change.

Open **Ignored findings** on Dashboard to review the decision history. **Stop ignoring** ends a rule for future runs. Other matching rules can still apply. A comparison treats an ignored failure as unverified.
