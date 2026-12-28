using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Verifies that each excluded path has a published example and no crawled pages.</summary>
public sealed class ExcludePathsAppliedCheck : AuditCheckBase
{
    public override string Id => "umbraco.exclude-paths.applied";
    public override string Title => "Excluded paths";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Info;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Verifies that each excluded path has a published example and no crawled pages";
    public override string Recommendation => "Check the configured paths against published URLs and crawler scope";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var paths = UmbracoHelpers.Scope(ctx.Services).ExcludePaths;
        if (paths.Length == 0)
            return CheckResult.Pass();

        var examples = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var reference = ctx.Services.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
        var cache = reference.UmbracoContext.Content;
        if (cache is null)
            return CheckResult.Skip("Published content unavailable");

        var urls = ctx.Services.GetRequiredService<IPublishedUrlProvider>();
        await foreach (var node in UmbracoHelpers.ContentAsync(ctx.Services, ct))
        {
            if (!node.Published || await cache.GetByIdAsync(node.Id) is not { } page)
                continue;
            foreach (var culture in node.PublishedCultures.DefaultIfEmpty(null))
            {
                var url = page.Url(urls, culture, UrlMode.Absolute);
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                    examples.UnionWith(paths.Where(path => Matches(uri.AbsolutePath, path)));
            }
        }

        var missing = paths.FirstOrDefault(path => !examples.Contains(path));
        if (missing is not null)
            return CheckResult.Fail("Exclude path '{0}' not effective", missing);

        var crawler = ctx.Services.GetRequiredService<Crawler>();
        var pages = await crawler.CrawlAsync(new AuditOptions(), ct);
        try
        {
            foreach (var page in pages)
            {
                ct.ThrowIfCancellationRequested();
                var actual = new Uri(page.Url).AbsolutePath;
                var leaked = paths.FirstOrDefault(path => Matches(actual, path));
                if (leaked is not null)
                    return CheckResult.Fail("Exclude path '{0}' not effective", leaked);
            }
            return CheckResult.Pass();
        }
        finally
        {
            foreach (var page in pages)
                page.Http.Dispose();
        }

        static bool Matches(string actual, string path)
        {
            var prefix = path.TrimEnd('/');
            return actual.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                actual.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
        }
    }
}
