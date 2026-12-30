using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class ScoreTests
{
    private const string Runs = TestHost.Api + "/runs";

    [Fact]
    public async Task LegacyAndCurrentReportsKeepTheirOriginalVersions()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var old = new AuditRun { Id = Guid.NewGuid(), HealthScore = 75m, TotalChecks = 4,
            PassedChecks = 3, Status = AuditRunStatus.Completed };
        db.Add(old);
        await db.SaveChangesAsync();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
            .RunAsync(new AuditOptions { Full = true, OnlyChecks = ["onpage.title.exists", "perf.lcp"], IncludePerformance = true });
        var history = await client.GetFromJsonAsync<PageResponse<RunDetailDto>>(Runs);
        var legacy = Assert.Single(history!.Items, r => r.Id == old.Id);
        Assert.Equal(75, legacy.HealthScore);
        Assert.Equal(1, legacy.ScoreVersion);
        var summary = Assert.Single(history.Items, r => r.Id == run.Id);
        Assert.Equal(4, summary.ScoreVersion);
        Assert.Equal(66.67m, summary.HealthScore);
        Assert.Equal(50m, summary.Coverage);
        Assert.Equal(3, summary.SkippedChecks);
        Assert.Equal(0, summary.ErrorChecks);
        Assert.Equal(summary.HealthScore, summary.Metrics!.Overall.HealthScore);
        var diff = await client.GetFromJsonAsync<AuditDiffDto>($"{Runs}/{run.Id}/diff/{old.Id}");
        Assert.True(diff!.DifferentScoreVersions);
        Assert.Equal("Unknown", diff.ConfigurationWarning);
        Assert.StartsWith("v1-", summary.Metrics.ConfigurationFingerprint);
        Assert.Contains(summary.Metrics.ConfigurationFingerprint!, await client.GetStringAsync($"{Runs}/{run.Id}/export?format=md"));
        Assert.Contains("Unknown audit configuration", await client.GetStringAsync($"{Runs}/{old.Id}/export?format=md"));
        Assert.Equal(1, diff.FromScoreVersion);
        Assert.Equal(4, diff.ToScoreVersion);
        var json = await client.GetFromJsonAsync<JsonElement>($"{Runs}/{run.Id}/export?format=json");
        Assert.Equal(4, json.GetProperty("scoreVersion").GetInt32());
        Assert.Equal(50, json.GetProperty("metrics").GetProperty("Overall").GetProperty("Coverage").GetDecimal());
        Assert.Contains("Coverage 50%", await client.GetStringAsync($"{Runs}/{run.Id}/export?format=md"));
        Assert.Contains(",4,66.67,True,50,3,0,", await client.GetStringAsync($"{Runs}/{run.Id}/export"));
    }

    [Fact]
    public async Task PageScoreAgreesWithStoredReport()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        using var response = await client.PostAsync(TestHost.Api + "/page/1?culture=en-US", null);
        response.EnsureSuccessStatusCode();
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        var first = page.GetProperty("results")[0];
        var path = $"{Runs}/{first.GetProperty("auditRunId").GetGuid()}";
        var stored = await client.GetFromJsonAsync<RunDetailDto>(path);
        var widget = await client.GetFromJsonAsync<JsonElement>($"{path}/results/{first.GetProperty("id").GetGuid()}/score");
        Assert.True(stored!.HasScore);
        Assert.Equal(stored.HealthScore, page.GetProperty("healthScore").GetDecimal());
        Assert.Equal(stored.HealthScore, widget.GetProperty("healthScore").GetDecimal());
        Assert.Equal(stored.Coverage, page.GetProperty("coverage").GetDecimal());
    }
}
