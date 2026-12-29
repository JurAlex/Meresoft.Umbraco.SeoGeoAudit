# Meresoft SEO GEO Audit

Find out why a page is hard to find in search engines and AI answers, without leaving Umbraco. The audit crawls the published site, runs 99 checks and shows the problems grouped by cause: a template, the shared layout or single pages.

## Read-only by design

An audit never changes content, media or files. It requests only the public pages of your own site. Google services are off until you connect them.

## What you get

- Checks of titles, headings, links, images, sitemaps, robots, structured data and content
- Checks for generative search: AI crawler access, llms.txt, authorship and question blocks
- A health score with coverage, trends and a comparison of two audits
- An audit tab on every document
- Findings split into work for editors and work for developers
- Export to CSV, JSON and Markdown
- Scheduled audits and profiles for document types
- Optional Google Search Console, PageSpeed Insights and Business Profile data

## Get started

Requires Umbraco 17.8.1 or a later 17 release on .NET 10 with SQL Server.

```bash
dotnet add package Meresoft.Umbraco.SeoGeoAudit
```

Start the site. Sign in as an administrator, open the **SEO GEO Audit** section and choose **Run audit**. Other groups get the section under **Users → User groups**.

The full documentation is in the [README on GitHub](https://github.com/Alex-Shturman/Meresoft.Umbraco.SeoGeoAudit#readme). Free and MIT licensed, made by [Meresoft](https://meresoft.com/). Bugs and ideas are welcome on the [issue tracker](https://github.com/Alex-Shturman/Meresoft.Umbraco.SeoGeoAudit/issues).
