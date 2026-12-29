using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class AuditPipelineTests
{
    [Theory]
    [InlineData(AuditTrigger.Manual)]
    [InlineData(AuditTrigger.Scheduled)]
    public async Task LegacyProvidersAreInactive(AuditTrigger trigger)
    {
        await using var host = new TestHost { OptionsSetup = o => {
            var legacy = o.Integrations.AiVisibility;
            legacy.Enabled = true;
            legacy.Providers = ["OpenAI", "Perplexity"];
            legacy.Queries = ["private"];
        }};
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var run = await service.RunAsync(new AuditOptions { Full = true, IncludeGeo = true, Trigger = trigger });
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        Assert.DoesNotContain(await db.AuditRunCheckResults.ToListAsync(), x => CheckScopes.Retired(x.CheckId));
        const string retired = "geo.ai-visibility.chatgpt";
        await Assert.ThrowsAsync<ArgumentException>(() => service.RunAsync(new AuditOptions { OnlyChecks = [retired] }));
        using var response = await client.PostAsJsonAsync(TestHost.Api + "/runs", new { full = true, onlyChecks = new[] { retired } });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(retired, await response.Content.ReadAsStringAsync());
        db.AuditRunCheckResults.Add(new() { Id = Guid.NewGuid(), AuditRunId = run.Id, CheckId = retired, DetailsJson = "private-answer" });
        await db.SaveChangesAsync();
        using var export = new StreamReader(await service.ExportAsync(run.Id, ExportFormat.Json));
        var json = await export.ReadToEndAsync();
        Assert.Contains(retired, json);
        Assert.DoesNotContain("private-answer", json);
    }

    private sealed record PageReport(int DocumentId, string Url, List<RunResultDto> Results);

    private static async Task<PageReport> AuditAsync(HttpClient client, int id, CancellationToken ct)
    {
        using var response = await client.PostAsync($"{TestHost.Api}/page/{id}?culture=en-US", null, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PageReport>(ct))!;
    }

    [Fact]
    public async Task FullAudit_CrawlsAndChecksThreePublishedPages()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var options = new AuditOptions { Full = true, IncludePerformance = true, IncludeGeo = true, Culture = "en-US" };
        var service = services.GetRequiredService<ISeoGeoAuditService>();
        var run = await service.RunAsync(options, ct);
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        Assert.Equal(AuditTrigger.Manual, run.Trigger);
        var db = services.GetRequiredService<AuditDbContext>();
        Assert.Equal(run.Id, await db.AuditRuns.Select(r => r.Id).SingleAsync(ct));
        var rows = await db.AuditRunCheckResults.AsNoTracking().ToListAsync(ct);
        Assert.Equal(72 * 3 + 13 + 4 + 7, rows.Count);
        Assert.Equal(96, rows.Select(r => r.CheckId).Distinct().Count());
        Assert.All(rows, row =>
        {
            Assert.Equal(run.Id, row.AuditRunId);
            Assert.True(row.Status != AuditStatus.Error, $"{row.CheckId}: {row.Message}");
        });
        var robots = Assert.Single(rows, r => r.CheckId == "tech.robots.exists");
        Assert.Null(robots.DocumentId);
        Assert.Equal(client.BaseAddress!.AbsoluteUri, robots.PageUrl);
        foreach (var id in new[] { 1, 2, 3 })
        {
            var page = rows.Where(r => r.DocumentId == id).ToList();
            Assert.Equal(72, page.Select(r => r.CheckId).Distinct().Count());
            Assert.All(page, r => Assert.Equal($"{client.BaseAddress}{id}", r.PageUrl));
            var title = Assert.Single(page, r => r.CheckId == "onpage.title.exists");
            Assert.Equal(id == 1 ? AuditStatus.Failed : AuditStatus.Passed, title.Status);
        }
        await services.GetRequiredService<IAuditRunRepository>().UpdateAsync(run, ct);
        var snapshot = await db.AuditSnapshots.SingleAsync(ct);
        Assert.Equal(1, snapshot.SiteId);
        Assert.Equal(run.Id, db.Entry(snapshot).Property<Guid?>("RunId").CurrentValue);
        Assert.Equal("en-US", db.Entry(snapshot).Property<string>("Culture").CurrentValue);
        Assert.Equal(3, db.Entry(snapshot).Property<int?>("ScoreVersion").CurrentValue);
        Assert.Equal(run.FinishedAtUtc, snapshot.CapturedAtUtc);
        var scoped = rows.Where(r => r.PageUrl != null).ToArray();
        Assert.Equal(scoped.Count(r => r.Status != AuditStatus.NotApplicable), snapshot.TotalChecks);
        int Failed(AuditSeverity severity) => scoped.Count(r => r.Status == AuditStatus.Failed && r.Severity == severity);
        Assert.Equal(Failed(AuditSeverity.Critical), snapshot.CriticalCount);
        Assert.Equal(Failed(AuditSeverity.Warning), snapshot.WarningCount);
        Assert.Equal(Failed(AuditSeverity.Info), snapshot.InfoCount);
        Assert.Contains("Technical", snapshot.CategoryScoresJson);
        var stored = await db.AuditRuns.AsNoTracking().SingleAsync(ct);
        Assert.Equal(rows.Count(r => r.Status != AuditStatus.NotApplicable), stored.TotalChecks);
        Assert.Equal(rows.Count(r => r.Status == AuditStatus.Passed), stored.PassedChecks);
        Assert.Equal(rows.Count(r => r.Status == AuditStatus.Failed), stored.FailedChecks);
        static int Weight(AuditRunCheckResult row) => row.Severity switch
        {
            AuditSeverity.Critical => 10, AuditSeverity.Warning => 3, AuditSeverity.Info => 1, _ => 0
        };
        var assessed = rows.Where(r => r.Status is AuditStatus.Passed or AuditStatus.Failed).ToArray();
        var passedWeight = assessed.Where(r => r.Status == AuditStatus.Passed).Sum(Weight);
        Assert.Equal(Math.Round(100m * passedWeight / assessed.Sum(Weight), 2), stored.HealthScore);
    }

    [Fact]
    public async Task SchedulerTickCreatesOneFullRun()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var host = new TestHost();
        using var client = host.CreateClient();
        using var scheduler = ActivatorUtilities.CreateInstance<AuditScheduler>(host.Services);
        var run = await scheduler.RunOnceAsync(timeout.Token);
        Assert.Equal(AuditTrigger.Scheduled, run.Trigger);
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        Assert.Equal(run.Id, await db.AuditRuns.Select(r => r.Id).SingleAsync(timeout.Token));
        Assert.False(await db.AuditRunCheckResults.AnyAsync(r => r.Category == AuditCategory.Geo || r.Category == AuditCategory.Performance, timeout.Token));
        var documents = await db.AuditRunCheckResults.Where(r => r.AuditRunId == run.Id && r.DocumentId != null)
            .Select(r => r.DocumentId).Distinct().OrderBy(id => id).ToArrayAsync(timeout.Token);
        Assert.Equal(new int?[] { 1, 2, 3 }, documents);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task DomainChecksAreSharedAcrossCulturesButNotDomains(bool separateDomain, int count)
    {
        await using var host = new TestHost { AlternateCulture = true, AlternateDomain = separateDomain };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().RunAsync(new AuditOptions
        {
            Full = true, IncludeGeo = true, Trigger = AuditTrigger.Scheduled,
            OnlyChecks = ["geo.ai-visibility.gsc", "tech.domains.multisite", "umbraco.media.unused"]
        });
        Assert.Equal(AuditTrigger.Scheduled, run.Trigger);
        var rows = await scope.ServiceProvider.GetRequiredService<ICheckResultRepository>().GetByRunAsync(run.Id, default);
        Assert.Equal(2 * count + 1, rows.Count);
        Assert.All(rows, r => Assert.Null(r.DocumentId));
        Assert.Single(rows, r => r.CheckId == "umbraco.media.unused" && r.PageUrl == null);
        foreach (var id in new[] { "geo.ai-visibility.gsc", "tech.domains.multisite" })
        {
            var urls = rows.Where(r => r.CheckId == id).Select(r => r.PageUrl).Distinct().ToList();
            Assert.Equal(count, urls.Count);
            Assert.Equal(separateDomain, urls.Any(url => url!.StartsWith("https://second.test/")));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task FiltersAreAppliedBeforeOnlyChecks(int pages)
    {
        await using var host = new TestHost { PageCount = pages, ExcludedPaths = ["/2"] };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().RunAsync(
            new AuditOptions { Full = true, OnlyChecks = ["ONPAGE.TITLE.EXISTS", "tech.robots.exists"] });
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        Assert.Equal(pages == 0 ? 0 : 3, run.TotalChecks);
        var rows = await scope.ServiceProvider.GetRequiredService<ICheckResultRepository>().GetByRunAsync(run.Id, default);
        Assert.Equal(run.TotalChecks, rows.Count);
        if (pages > 0)
        {
            Assert.Equal(new int?[] { 1, 3 }, rows.Where(r => r.CheckId == "onpage.title.exists")
                .Select(r => r.DocumentId).Order());
            Assert.Single(rows, r => r.CheckId == "tech.robots.exists");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedFullRunHasFinalStatus(bool cancel)
    {
        using var source = new CancellationTokenSource();
        await using var host = new TestHost { TimeoutMinutes = cancel ? 60 : 0, OnCrawl = cancel ? source.Cancel : null };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.RunAsync(new AuditOptions { Full = true }, source.Token));
        var run = await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRuns.AsNoTracking().SingleAsync();
        Assert.Equal(cancel ? AuditRunStatus.Cancelled : AuditRunStatus.Failed, run.Status);
        Assert.NotNull(run.FinishedAtUtc);
        if (!cancel) Assert.Equal("Audit timeout", run.ErrorMessage);
    }

    [Fact]
    public async Task BatchBoundaryDoesNotLoseResultsOnCheckTimeout()
    {
        await using var host = new TestHost { PageCount = 8 };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().RunAsync(
            new AuditOptions { Full = true, IncludeGeo = true, IncludePerformance = true, CheckTimeoutMinutes = 0 });
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        var rows = await scope.ServiceProvider.GetRequiredService<ICheckResultRepository>().GetByRunAsync(run.Id, default);
        Assert.Equal(72 * 8 + 24, rows.Count);
        Assert.Equal(rows.Count, run.TotalChecks);
        Assert.All(rows, r =>
        {
            Assert.Equal(AuditStatus.Error, r.Status);
            Assert.Equal("timeout", r.Message);
        });
    }

    [Fact]
    public async Task Diff_ReportsNewResolvedAndPersistentIssues()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var host = new TestHost();
        using var client = host.CreateClient();
        var before = (await AuditAsync(client, 1, ct)).Results[0].AuditRunId;
        host.HasTitle = true;
        host.HasHeading = false;
        var after = (await AuditAsync(client, 1, ct)).Results[0].AuditRunId;
        var diff = await client.GetFromJsonAsync<AuditDiffDto>($"{TestHost.Api}/runs/{after}/diff/{before}", ct);
        Assert.Equal(before, diff!.FromRunId);
        Assert.Equal(after, diff.ToRunId);
        Assert.True(diff.NewIssues > 0 && diff.ResolvedIssues > 0 && diff.PersistentIssues > 0);
        Assert.Contains(diff.Entries, x => x.CheckId == "onpage.title.exists" &&
            x.PreviousStatus == AuditStatus.Failed && x.CurrentStatus == AuditStatus.Passed);
        Assert.Contains(diff.Entries, x => x.CheckId == "onpage.h1.exists" &&
            x.PreviousStatus == AuditStatus.Passed && x.CurrentStatus == AuditStatus.Failed);
        Assert.Contains(diff.Entries, x => x.CheckId == "tech.robots.sitemap-link" &&
            x.PreviousStatus == AuditStatus.Failed && x.CurrentStatus == AuditStatus.Failed);
    }

    [Fact]
    public async Task PageAuditLeavesSiteFilesUnchanged()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var host = new TestHost();
        const string original = "User-agent: *\r\nDisallow: /internal\r\n";
        await File.WriteAllTextAsync(host.Robots, original, ct);
        using var client = host.CreateClient();
        var report = await AuditAsync(client, 1, ct);
        var issue = Assert.Single(report.Results, r => r.CheckId == "tech.robots.sitemap-link" && r.Status == "Failed");
        Assert.Equal(System.Net.HttpStatusCode.NotFound,
            (await client.PostAsync($"{TestHost.Api}/fix/{issue.Id}", null, ct)).StatusCode);
        Assert.Equal(original, await File.ReadAllTextAsync(host.Robots, ct));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(host.Robots)!, "llms.txt")));
    }
}
