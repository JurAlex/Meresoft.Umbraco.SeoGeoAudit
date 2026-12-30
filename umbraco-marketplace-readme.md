# Meresoft SEO GEO Audit

Review SEO and GEO readiness inside Umbraco. Choose from 107 checks across seven categories. Group findings by problem, page, document type or template to see where a change will help most.

## Read-only by design

An audit never changes content, media or files. External link and off-site Open Graph image checks are opt-in. Google services are off until you connect them.

## What you get

- Checks of titles, headings, links, images, sitemaps, robots, structured data and content
- Checks for generative search: AI crawler access, llms.txt, authorship and question blocks
- A health score with coverage, trends and a comparison of two audits
- Quick and Complete audits on the document tab
- Findings split into work for editors and work for developers
- Export to CSV, JSON and Markdown
- Scheduled audits, custom document profiles and time-limited exceptions with a decision history
- Optional Google Search Console, PageSpeed Insights and Business Profile data

## Get started

Requires Umbraco 17.8.1 or a later 17 release on .NET 10 with SQL Server.

```bash
dotnet add package Meresoft.Umbraco.SeoGeoAudit
```

Start the site. Sign in as an administrator, open the **SEO GEO Audit** section and choose **Run audit**. Other groups get the section under **Users → User groups**.

The full documentation is in the [README on GitHub](https://github.com/meresoft-dev/Meresoft.Umbraco.SeoGeoAudit#readme). Free and MIT licensed, made by [Meresoft](https://meresoft.com/). Bugs and ideas are welcome on the [issue tracker](https://github.com/meresoft-dev/Meresoft.Umbraco.SeoGeoAudit/issues).
