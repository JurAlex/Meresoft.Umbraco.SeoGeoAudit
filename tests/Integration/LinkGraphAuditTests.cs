using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class LinkGraphAuditTests
{
    private static readonly string[] Graph = ["tech.links.depth", "tech.links.inbound", "tech.links.orphans"];

    private static async Task<AuditRunCheckResult[]> AuditAsync(TestHost host, params string[] checks)
    {
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().RunAsync(new AuditOptions { Full = true, SiteId = 1, OnlyChecks = checks });
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRunCheckResults.AsNoTracking()
            .Where(r => r.AuditRunId == run.Id && Graph.Contains(r.CheckId)).OrderBy(r => r.CheckId).ToArrayAsync();
    }

    private static TestHost Site(int maxPages = 100) => new()
    {
        OptionsSetup = o => o.Engine.MaxPagesPerRun = maxPages,
        ObserveRequest = async (context, next) =>
        {
            if (context.Request.Path != "/1") { await next(context); return; }
            context.Response.ContentType = "text/html";
            await context.Response.WriteAsync("<a href='/2'>Two</a>");
        }
    };

    /// <summary>The links must be known whether other checks have read the pages or not.</summary>
    [Theory]
    [InlineData("onpage.title.exists")]
    [InlineData("tech.links.orphans")]
    public async Task ASiteAuditListsPagesWithoutLinksOnce(string other)
    {
        await using var host = Site();
        var rows = await AuditAsync(host, [.. Graph, other]);
        Assert.Equal(Graph, rows.Select(r => r.CheckId));
        Assert.Equal([AuditStatus.Passed, AuditStatus.Failed, AuditStatus.Failed], rows.Select(r => r.Status));
        Assert.EndsWith("/2", Assert.Single(Violations.Read(rows[1].DetailsJson)!.Items).Target);
        Assert.EndsWith("/3", Assert.Single(Violations.Read(rows[2].DetailsJson)!.Items).Target);
        Assert.All(rows, r => Assert.Null(r.DocumentId));
    }

    [Fact]
    public async Task ATruncatedAuditDoesNotJudgeLinks()
    {
        await using var host = Site(2);
        Assert.All(await AuditAsync(host, Graph), r => Assert.Equal(AuditStatus.Skipped, r.Status));
    }

    [Fact]
    public async Task APageAuditHasNoLinkGraph()
    {
        await using var host = Site();
        using var client = host.CreateClient();
        var report = await (await client.PostAsync(TestHost.Api + "/page/1?culture=en-US", null)).Content.ReadAsStringAsync();
        Assert.Contains("tech.http.soft-404", report);
        Assert.DoesNotContain("tech.links.", report);
    }
}
