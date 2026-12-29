using System.Collections.Concurrent;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class PageAuditTests
{
    [Fact]
    public async Task SitemapLargerThanTheResponseCacheIsDownloadedOnce()
    {
        const int pages = 12;
        // Together the pages exceed the 32 MiB response budget.
        var padding = $"<!--{new string('x', 4 << 20)}-->";
        var calls = new ConcurrentDictionary<string, int>();
        await using var host = new TestHost
        {
            PageCount = pages,
            ObserveRequest = async (context, next) =>
            {
                calls.AddOrUpdate($"{context.Request.Method} {context.Request.Path}", 1, (_, n) => n + 1);
                if (!int.TryParse(context.Request.Path.Value.AsSpan(1), out var id)) { await next(context); return; }
                context.Response.ContentType = "text/html";
                if (HttpMethods.IsGet(context.Request.Method))
                    await context.Response.WriteAsync($"<title>Same page title</title><meta name=robots content={(id > 9 ? "noindex" : "index")}>" +
                        $"<main>one two three four five {id}</main>{padding}");
            }
        };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var page = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().AuditPageAsync(1, "en-US");

        CheckRow Row(string id) => page.Results.Where(r => r.CheckId == id).Select(r => new CheckRow(r.Status, r.Message)).Single();
        Assert.StartsWith("3 of 12 sitemap URLs", Row("tech.sitemap.index-bloat").Message);
        Assert.Equal(AuditStatus.Failed, Row("onpage.title.unique").Status);
        Assert.Equal(AuditStatus.Passed, Row("geo.topic-depth").Status);
        // Other checks read the audited page itself, so only the remaining pages show a repeated pass over the sitemap.
        for (var id = 2; id <= pages; id++) Assert.Equal((id, 1), (id, calls[$"GET /{id}"]));

        // The report keeps the catalog order whatever order the checks ran in.
        var expected = scope.ServiceProvider.GetRequiredService<IAuditCheckRegistry>().GetAll()
            .Where(c => CheckScopes.For(c.Id) != CheckScope.Installation).Select(c => c.Id);
        Assert.Equal(expected, page.Results.Select(r => r.CheckId));
        Assert.Equal(page.Results.Count, await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRunCheckResults.CountAsync());
    }

    private sealed record CheckRow(AuditStatus Status, string? Message);
}
