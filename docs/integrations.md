# Integration setup

[Home](../README.md) · [Settings API](api.md#save-settings)

Providers are disabled by default. Configure them in **SEO GEO Audit → Settings → Integrations** or `Meresoft:SeoGeoAudit:Integrations`. Database settings take precedence. Start with one provider and one published page.

This example shows the `Integrations` object without credentials. Enable only configured services.

```json
{
  "GoogleSearchConsole": { "Enabled": false, "ClientId": "" },
  "PageSpeedInsights": { "Enabled": false, "CacheHours": 24, "MaxPagesPerRun": 50 },
  "GoogleBusinessProfile": { "Enabled": false, "ClientId": "" }
}
```

Supply initial credentials through environment variables.

| Secret | Environment variable |
|---|---|
| OAuth Google | `Meresoft__SeoGeoAudit__Integrations__GoogleSearchConsole__ClientSecret` |
| OAuth Business Profile | `Meresoft__SeoGeoAudit__Integrations__GoogleBusinessProfile__ClientSecret` |
| PageSpeed | `Meresoft__SeoGeoAudit__Integrations__PageSpeedInsights__ApiKey` |

## Site mappings and connection tests

Place `ExternalServices` alongside `Integrations` in the application configuration.

```json
{
  "ExternalServices": {
    "Sites": {
      "1058": {
        "Domain": "example.org",
        "SearchConsoleProperty": "sc-domain:example.org",
        "BusinessLocation": "locations/123456"
      }
    }
  }
}
```

Use the exact hostname without scheme or path. Each domain must identify a single root. Shared hosts disable automatic profile selection. Restart after changing host configuration.

Save settings and choose a site and provider in **Settings → Test connection**. Under `/umbraco/management/api/v1/seogeoaudit`, use `GET /integrations/sites` and `POST /integrations/{siteId}/test/{provider}` with Integrations and site access. Supported names are `googleSearchConsole`, `pageSpeedInsights` and `googleBusinessProfile`. PSI requests a mobile report and may consume quota. Diagnostics omit credentials and provider response bodies.

## Google Search Console

1. Create a web OAuth client with Search Console access. Set the exact callback, for example `https://cms.example.org/umbraco/backoffice/seogeoaudit/gsc/callback`. Behind a reverse proxy verify the public host and HTTPS scheme.
2. Set `Enabled = true`, enter `ClientId` and `ClientSecret` and save.
3. Sign into the backoffice as an administrator over HTTPS. In **Settings → Test connection** choose Google Search Console and **Connect with Google**, or open `/umbraco/backoffice/seogeoaudit/gsc/authorize`. Grant read access. Complete the callback as the same user within ten minutes. Expect `Search Console connected.`
4. Use `IGscIntegration.ListSitesAsync` to verify the URL or domain property. The client excludes unverified resources and checks that the selected property covers the URL. It refreshes credentials on expiry or the first 401. The protected global record is `GoogleSearchConsole.OAuth.v1`.

`geo.ai-visibility.gsc` covers 28 days ending yesterday UTC. Missing generative scope, property or rows give `Skipped`. Network or parsing failures give `Error`. A report with zero impressions and mentions gives `Failed`. OAuth success alone does not ensure report availability.

## PageSpeed Insights

Enable `PageSpeedInsights.Enabled` and provide `ApiKey`. Choose a public page Google can fetch. For local URLs run the [simulated integration tests](testing.md#fast-tests).

The client requests `performance` for desktop and mobile and stores both in `DetailsJson`. Desktop determines the score with mobile fallback on error. LCP, FCP and TTFB use seconds, INP uses milliseconds and CLS is unitless. Missing metrics give `Skipped`.

The process cache uses URL and strategy. Transient errors allow three retries respecting `Retry-After`. Waits over 30 seconds abort the request. Set `CacheHours = 0` to disable storage. Both strategies share a page slot under `MaxPagesPerRun`. Check provider quotas before scheduling.

## Google Business Profile

1. Request [access to the Business Profile APIs](https://developers.google.com/my-business/content/prereqs) for your Google Cloud project and enable the Business Information API. Until Google approves the project its quota is zero and the connection test returns an error.
2. Create a web OAuth client, or use the Search Console client, and add the exact callback, for example `https://cms.example.org/umbraco/backoffice/seogeoaudit/business-profile/callback`.
3. Configure `Domain` and `BusinessLocation` for the root. Set `Enabled = true`, enter `ClientId` and `ClientSecret` and save.
4. With Integrations and site access, choose the site and Google Business Profile in **Settings → Test connection** and select **Connect with Google**. Sign in with an account that manages the location, within ten minutes. Expect `Business Profile connected.` Repeat for each site.
5. Test the connection and a page with `LocalBusiness` JSON-LD. The check compares name, phone and address ignoring case and formatting. A missing profile or schema gives `Skipped`. Mismatches identify the fields.

Google offers only one permission for business profiles, which also covers changes. The plugin only reads the configured location. Access is renewed on expiry or the first 401. Data Protection binds it to the site, domain and location, so connect again after remapping. To withdraw it, use [your Google account permissions](https://myaccount.google.com/permissions). While the consent screen of the Google project is in testing, Google ends the access after seven days.

Without an OAuth client you can send an access token as a JSON string over HTTPS to `PUT /umbraco/management/api/v1/seogeoaudit/integrations/{siteId}/business-profile`. It can have up to 4,096 characters and is not renewed. The last saved credential of a site replaces the previous one.

## Publish llms.txt

`LlmsTxtGenerator.GenerateAsync(pages, ct)` returns Markdown with unique URLs. Publish it at `/llms.txt` and check for HTTP 200. The generator alone does not write files. A minimal manual example follows.

```text
# Example

## Documentation
- [Getting started](/guide/)
```

## Integrations Analytics

Choose a site in **SEO GEO Audit → Integrations Analytics**. Read, Integrations and site access are required. Refresh reads saved results without contacting providers. Each panel uses the latest completed run containing the check. Enable the relevant providers and run GEO and Performance checks to collect data.

- Search Console reports daily web searches for the host over the preceding 28 days. Impressions weight average position. CTR equals clicks divided by impressions.
- PageSpeed shows both strategies by page and language. Business Profile compares the displayed page's LocalBusiness markup with Google.

Disabled services, skipped measurements and empty history show **No data**. Measurement errors appear separately.

## Connection test results

Test connection uses the saved provider settings and the HTTPS root of the configured domain. A successful connection confirms access for that operation. Run an audit to collect report data. The plugin can show an older saved measurement even after you change credentials.

| Returned status | What to do |
|---|---|
| connected | Run the relevant category, then check the panel date and measurement. |
| disabled | Enable this provider and save the configuration. |
| unknown_site | Verify the numeric site ID and DNS hostname in ExternalServices.Sites. |
| ambiguous_site | Check that exactly one configured site maps to the hostname. |
| property_denied | Verify OAuth access and that the Search Console property covers the tested URL. |
| no_profile | Verify the BusinessLocation, token, account access and mapping. |
| access_denied | Check credentials, consent and provider permissions. Connect with Google again if the consent was withdrawn. |
| unavailable | Check connectivity, API quota, provider availability and valid measurements. |

## Which measurements affect health?

| Category and integration | Inputs to the score | Information for investigation |
|---|---|---|
| Geo · Search Console | [Generative report](checks.md#geoai-visibilitygsc) with positive impressions or brand mentions | Web searches, clicks, impressions, click-through rate and average position are separate analytics. Daily web data can be present even if the generative report is unavailable. |
| Geo · Business Profile | [Name, address and telephone agreement](checks.md#geonapgbp) with the first LocalBusiness entity | Compare the site and provider values and review each mismatched field. The panel represents a selected measurement. Inspect findings for all page mismatches. |
| Performance · PageSpeed | Five separate checks below | Inspect both strategies, the page URL and culture. A missing metric in an otherwise valid desktop result can be skipped even if the mobile report includes it. |

| Measurement | Passing value | What to inspect first |
|---|---:|---|
| [LCP](checks.md#perflcp) | ≤ 2.5 s | Loading and rendering of the largest content element |
| [INP](checks.md#perfinp) | ≤ 200 ms | Long tasks delaying interaction feedback |
| [CLS](checks.md#perfcls) | ≤ 0.1 | Layout space reserved for images and late content |
| [FCP](checks.md#perffcp) | ≤ 1.8 s | Render-blocking resources before first content |
| [TTFB](checks.md#perfttfb) | ≤ 0.8 s | Server response time and caching |

The plugin reads Lighthouse audit numericValue fields. It converts largest-contentful-paint, first-contentful-paint and server-response-time from milliseconds to seconds. It keeps cumulative-layout-shift unitless and interaction-to-next-paint in milliseconds, falling back to experimental-interaction-to-next-paint when necessary.

These are plugin cutoffs. The overall Google performance score is not a multiplier. Each evaluated row contributes its configured severity weight under the [health formula](user-guide.md#scoring-and-coverage). Disabled or unavailable measurements can reduce coverage. A test request can consume quota without creating a report.

## Privacy and local testing

PageSpeed receives a URL to fetch. Search Console uses the authorized property and reporting period. Business Profile requests the configured location. Only enable providers for sites you are authorized to measure. Keep keys, tokens and real visitor data out of test fixtures. Integration evidence may include URLs and contact details. Restrict report and export access and retain the Data Protection key ring.

For a local regression run use `dotnet test tests/Integration` from the repository root. Simulated responses validate plugin behavior without real credentials. They do not confirm a live Google account, quota or property. Live verification requires a reachable public page for PageSpeed, an authorized Search Console property for search metrics or a permitted location for Business Profile. The [test site procedure](testing.md#t34-on-the-existing-po_site-preview) does not require enabling any of them.
