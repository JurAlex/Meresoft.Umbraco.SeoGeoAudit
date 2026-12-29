using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class LatestSiteAuditTests
{
    [Fact]
    public async Task LegacyPrioritiesMatchExportsAndKeepOriginalScore()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, Status = AuditRunStatus.Completed, HealthScore = 42, TotalChecks = 12, FailedChecks = 3 });
        foreach (var status in Enum.GetValues<AuditStatus>())
        foreach (var level in Enum.GetValues<AuditSeverity>())
            db.Add(new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = id, CheckId = "legacy", Status = status, Severity = level });
        await db.SaveChangesAsync();
        var path = $"{Runs}/{id}";
        var run = await client.GetFromJsonAsync<RunDetailDto>(path);
        Assert.Equal(42, run!.HealthScore);
        Assert.Equal(new[] {1,1,1,4,1}, run.PriorityCounts);
        var rows = (await client.GetFromJsonAsync<PageResponse<RunResultDto>>(path + "/results"))!.Items;
        Assert.Equal(new[] {"P1","P2","P3","R"}, rows.Take(4).Select(r => r.Priority));
        Assert.All(rows.Skip(4), r => Assert.Null(r.Priority));
        var api = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        foreach (var format in Enum.GetValues<ExportFormat>())
        {
            using var reader = new StreamReader(await api.ExportAsync(id,format));
            var text = await reader.ReadToEndAsync();
            foreach (var key in new[] {"P1","P2","P3"}) Assert.Contains(key,text);
            Assert.Contains("priority", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task TrendComparesOnlyMatchingChecks()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        Task<AuditRun> Run(string check) => service.RunAsync(new AuditOptions { Full = true, OnlyChecks = [check] });
        var first = await Run("onpage.title.exists");
        await Run("onpage.h1.exists");
        await Run("onpage.title.exists");
        var data = await client.GetFromJsonAsync<JsonElement>(Dashboard);
        Assert.Equal(first.Id, data.GetProperty("items")[0].GetProperty("comparableRunId").GetGuid());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("items")[1].GetProperty("comparableRunId").ValueKind);
    }

    [Fact]
    public async Task RoutingRequiresEvidenceAndRespectsDocumentAccess()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.Equal(services.GetRequiredService<IAuditCheckRegistry>().GetAll().Select(x => x.Id).Order(),
            Engine.FindingClassification.KnownChecks.Order());
        var db = services.GetRequiredService<AuditDbContext>();
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, Status = AuditRunStatus.Completed, SiteId = 1, TotalChecks = 3 });
        foreach (var check in new[] {"onpage.title.exists","legacy.unknown","tech.https.final"})
        {
            var row = new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = id, DocumentId = 1,
                CheckId = check, Severity = AuditSeverity.Critical, Status = AuditStatus.Failed };
            db.Add(row);
            db.Add(new ResultScope(row.Id,id,1,"en-US") { EditorField = "metaTitle" });
        }
        await db.SaveChangesAsync();
        var path = $"{Runs}/{id}/results?target=";
        async Task<PageResponse<RunResultDto>> Read(string target) =>
            (await client.GetFromJsonAsync<PageResponse<RunResultDto>>(path+target))!;
        var ui = await Read("Umbraco");
        Assert.Equal("onpage.title.exists",Assert.Single(ui.Items).CheckId);
        Assert.Equal(new[]{1,0,0,0,0},ui.PriorityCounts);
        Assert.NotNull(ui.Items[0].DocumentKey);
        Assert.Empty((await Read("Umbraco&priority=P3")).Items);
        var dev = await Read("Developer");
        Assert.Equal(2,dev.Total);
        Assert.All(dev.Items, row => Assert.Equal("Developer",row.ResolutionTarget));
        Assert.Equal(3,ui.Items.Concat(dev.Items).Select(x => x.Id).Distinct().Count());
        var api = services.GetRequiredService<ISeoGeoAuditService>();
        using var json = new StreamReader(await api.ExportAsync(id,ExportFormat.Json));
        var exported = JsonDocument.Parse(await json.ReadToEndAsync()).RootElement.GetProperty("results");
        Assert.Equal(1,exported.EnumerateArray().Count(x => x.GetProperty("resolutionTarget").GetString() == "Umbraco"));
        using var md = new StreamReader(await api.ExportAsync(id,ExportFormat.Markdown));
        var report = await md.ReadToEndAsync();
        Assert.Contains("## Fix in Umbraco (1)",report);
        Assert.Contains("## Developer (2)",report);
        client.DefaultRequestHeaders.Authorization = new("Bearer","reader");
        var restricted = Assert.Single((await Read("Umbraco")).Items);
        Assert.Null(restricted.DocumentKey);
        Assert.Null(restricted.EditorField);
    }

    private const string Dashboard = TestHost.Api + "/dashboard?categories=OnPage";
    private const string Runs = TestHost.Api + "/runs";

    [Fact]
    public async Task SinglePageSiteRemainsAfterWidgetAndUnsuccessfulRuns()
    {
        await using var host = new TestHost { PageCount = 1, HasTitle = true };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>(Dashboard)).GetProperty("items").EnumerateArray());
        var site = await service.RunAsync(new AuditOptions { Full = true, Trigger = AuditTrigger.Scheduled,
            OnlyChecks = ["onpage.title.exists"] });
        await service.AuditPageAsync(1, "en-US");
        foreach (var status in new[] { AuditRunStatus.Completed, AuditRunStatus.Cancelled, AuditRunStatus.Failed })
        {
            var entry = db.AuditRuns.Add(new AuditRun { Id = Guid.NewGuid(), Status = status, StartedAtUtc = DateTime.UtcNow });
            if (status != AuditRunStatus.Completed) entry.Property<bool?>("IsSiteAudit").CurrentValue = true;
        }
        await db.SaveChangesAsync();
        var dashboard = await client.GetFromJsonAsync<JsonElement>(Dashboard);
        var item = Assert.Single(dashboard.GetProperty("items").EnumerateArray());
        Assert.Equal(site.Id, item.GetProperty("id").GetGuid());
        Assert.Equal(1, dashboard.GetProperty("pageCount").GetInt32());
        Assert.Equal(new[] {0,0,0,0,0}, item.GetProperty("priorityCounts").Deserialize<int[]>());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("comparableRunId").ValueKind);
        Assert.Empty(dashboard.GetProperty("problems").EnumerateArray());
        Assert.Equal(5, (await client.GetFromJsonAsync<PageResponse<RunDetailDto>>(Runs))!.Total);
        Assert.Equal(3, (await client.GetFromJsonAsync<PageResponse<RunDetailDto>>(Runs + "?siteAuditsOnly=true"))!.Total);
    }

    [Fact]
    public async Task FiltersAreAppliedBeforePagingAcrossSites()
    {
        await using var host = new TestHost { MultiSite = true };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var run = new AuditRun { Id = Guid.NewGuid(), Status = AuditRunStatus.Completed, TotalChecks = 27 };
        db.AuditRuns.Add(run).Property<bool?>("IsSiteAudit").CurrentValue = true;
        for (var i = 0; i < 27; i++)
        {
            var row = new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = run.Id, DocumentId = 1,
                CheckId = "onpage.title.length", Severity = AuditSeverity.Warning, Category = AuditCategory.OnPage,
                PageUrl = "https://example.test/path/" + i, Status = i == 25 ? AuditStatus.Error : AuditStatus.Failed };
            db.Add(row);
            db.Add(new ResultScope(row.Id,run.Id,i == 26 ? 3 : 1,"en-US") { EditorField = i == 0 ? "metaTitle" : null });
        }
        await db.SaveChangesAsync();
        var chart = await client.GetFromJsonAsync<JsonElement>(Dashboard);
        var series = chart.GetProperty("sites").EnumerateArray().ToDictionary(x => x.GetProperty("siteId").GetInt32(),
            x => x.GetProperty("items")[0].GetProperty("priorityCounts").Deserialize<int[]>());
        Assert.Equal(new[] {0,25,0,1,0}, series[1]);
        Assert.Equal(new[] {0,1,0,0,0}, series[3]);
        var filtered = await client.GetFromJsonAsync<JsonElement>(Dashboard + "&siteId=1");
        Assert.Equal(series[1], filtered.GetProperty("items")[0].GetProperty("priorityCounts").Deserialize<int[]>());
        var path = $"{Runs}/{run.Id}/results?categories=OnPage&siteId=1&severity=Warning&checkId=onpage.title.length&url=path&pageSize=20";
        async Task<PageResponse<RunResultDto>> Read(string query) =>
            (await client.GetFromJsonAsync<PageResponse<RunResultDto>>(path + query))!;
        var first = await Read("&target=Developer");
        var second = await Read("&target=Developer&page=2");
        var sorted = await Read("&target=Developer&sort=url&descending=true");
        Assert.Equal(first.Items.Concat(second.Items).Select(x => x.PageUrl).OrderDescending().Take(20),
            sorted.Items.Select(x => x.PageUrl));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path+"&sort=unknown")).StatusCode);
        Assert.Equal(24,first.Total);
        Assert.Equal(5,(await Read("&priority=P2&page=2")).Items.Count);
        Assert.Empty((await Read("&priority=P1")).Items);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync(path+"&priority=P4")).StatusCode);
        Assert.Equal(20,first.Items.Count);
        Assert.Equal(4,second.Items.Count);
        Assert.Equal(24,first.Items.Concat(second.Items).Select(x => x.Id).Distinct().Count());
        Assert.All(first.Items,x => Assert.Equal("P2",x.Priority));
        Assert.Equal("metaTitle",Assert.Single((await Read("&target=Umbraco")).Items).EditorField);
        var error = Assert.Single((await Read("&status=Error")).Items);
        Assert.Null(error.Priority);
        Assert.Null(error.ResolutionTarget);
        Assert.Empty((await Read("&exactUrl=true")).Items);
        Assert.Equal(26,(await Read("&issues=true")).Total);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync(path+"&target=unknown")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer","reader");
        Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync(path)).StatusCode);
    }
}
