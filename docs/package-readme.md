# Meresoft SEO GEO Audit for Umbraco 17

Checks a published Umbraco site for technical SEO, structured data and visibility in generative search (GEO). The package adds a backoffice section with 99 read-only checks, a site dashboard, history, exports and an audit tab on every document.

An audit never changes content, media or files. Findings explain what is wrong, which pages are affected and whether an editor or a developer can fix it.

## Requirements

- Umbraco 17.8.1 or a later 17 release on .NET 10.
- SQL Server. On another database, such as SQLite, the site works as usual and the plugin stays off with an explanation in its section.
- The web application can open the public URLs of its own site.

## Installation

```bash
dotnet add package Meresoft.Umbraco.SeoGeoAudit
```

Start the site. The plugin creates its tables on the first start. Give a user group access to the **SEO GEO Audit** section under **Users → User groups**, sign in again, open the section and choose **Run audit**.

No configuration is required. A full audit runs daily at 03:00 UTC. Change the schedule, limits and thresholds in the section under **Settings**. Google Search Console, PageSpeed Insights and Google Business Profile are off until you connect them.

## About

Free and MIT licensed. The full documentation is in the [repository](https://github.com/JurAlex/Meresoft.Umbraco.SeoGeoAudit#readme). Report bugs and ideas on the [issue tracker](https://github.com/JurAlex/Meresoft.Umbraco.SeoGeoAudit/issues).

Made by [Meresoft](https://meresoft.com/). See also [Meresoft Banners](https://www.nuget.org/packages/Meresoft.Umbraco.Banners), a free banner manager for Umbraco 17.
