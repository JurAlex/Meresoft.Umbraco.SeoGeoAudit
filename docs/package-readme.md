# Meresoft SEO GEO Audit for Umbraco 17

Checks a published Umbraco site for technical SEO, structured data and readiness for generative search (GEO). The package adds a backoffice section with 107 read-only checks, a site dashboard, history, exports and an audit tab on every document.

An audit never changes content, media or files. Findings explain what is wrong, which pages are affected and whether an editor or a developer can fix it.

## Requirements

- Umbraco 17.8.1 or a later 17 release on .NET 10.
- SQL Server. On another database, such as SQLite, the site works as usual and the plugin stays off with an explanation in its section.
- The web application can open the public URLs of its own site.

## Installation

```bash
dotnet add package Meresoft.Umbraco.SeoGeoAudit
```

Start the site. The plugin creates its tables on the first start. Sign in as an administrator, open the **SEO GEO Audit** section and choose **Run audit**. Other groups get the section under **Users → User groups**.

No configuration is required. The default daily crawl at 03:00 UTC covers five categories. Select **Performance** and **GEO** on Dashboard for a manual run across all seven. On a document, choose **Quick** after editing or **Complete** to include shared site checks. Change the schedule, limits and thresholds in the section under **Settings**. Google Search Console, PageSpeed Insights and Google Business Profile are off until you connect them.

## Upgrading

Keep the existing audit tables and migration state. Start one application instance with schema permissions first. The new migration records when and by whom an ignored finding was restored. Previous reports retain their original score versions. See the [upgrade procedure](https://github.com/meresoft-dev/Meresoft.Umbraco.SeoGeoAudit#upgrade-an-existing-installation).

## About

Free and MIT licensed. The full documentation is in the [repository](https://github.com/meresoft-dev/Meresoft.Umbraco.SeoGeoAudit#readme). Report bugs and ideas on the [issue tracker](https://github.com/meresoft-dev/Meresoft.Umbraco.SeoGeoAudit/issues).

Made by [Meresoft](https://meresoft.com/). See also [Meresoft Banners](https://www.nuget.org/packages/Meresoft.Umbraco.Banners), a free banner manager for Umbraco 17.
