using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class UpgradeHistoryTests
{
    [SqlServerFact]
    public async Task LegacyHistorySurvivesUpgradeAndRestart()
    {
        const string release = "Meresoft.SeoGeoAudit.IgnoreRules";
        const string baseline = "Meresoft.SeoGeoAudit.ResultTemplates";
        var stages = new List<string>();
        await using var database = await SqlServerDatabase.CreateAsync(async (connection, stage) =>
        {
            stages.Add(stage);
            if (stage == release)
                await SqlServerDatabase.ExecuteAsync(connection, """
                    INSERT SeoGeoAuditIgnoreRules (Id,RootId,CheckId,Reason,CreatedAtUtc,CreatedByUserId,CreatedBy)
                    VALUES (NEWID(),1,'content.thin','Before upgrade',GETUTCDATE(),42,'Owner');
                    """);
            if (stage == "Meresoft.SeoGeoAudit.InitialCreate")
                await SqlServerDatabase.ExecuteAsync(connection, """
                    INSERT SeoGeoAuditRuns VALUES (NEWID(), GETUTCDATE(), GETUTCDATE(), 1, 0, 1, 'en', 4, 3, 1, 75, NULL);
                    INSERT SeoGeoAuditSnapshots VALUES (NEWID(), 1, GETUTCDATE(), 75, '{}', 4, 1, 1, 0, 0);
                    INSERT SeoGeoAuditSettings VALUES (NEWID(), 1, 'en', 'legacy', '{"saved":true}', GETUTCDATE(), 42);
                    INSERT SeoGeoAuditFixLogs VALUES (NEWID(), NEWID(), 'legacy', 1, 'en', '{"old":1}', '{}', 42, GETUTCDATE(), 0, NULL, NULL);
                    """);
            if (stage is "Meresoft.SeoGeoAudit.ScoreMetrics" or baseline)
            {
                int version = stage == baseline ? 3 : 2;
                await SqlServerDatabase.ExecuteAsync(connection, $$$"""
                    INSERT SeoGeoAuditRuns (Id,StartedAtUtc,FinishedAtUtc,Status,[Trigger],SiteId,TotalChecks,PassedChecks,FailedChecks,HealthScore,ScoreMetricsJson)
                    VALUES (NEWID(), GETUTCDATE(), GETUTCDATE(), 1, 0, 1, 4, 3, 1, 75,
                    '{"Version":{{{version}}},"Overall":{"HealthScore":75,"HasScore":true,"Coverage":100,"Passed":3,"Failed":1},"Categories":{}}');
                    """);
            }
        }, stopAt: release);
        Assert.Equal(release, stages.Last());
        Assert.Equal(1, await database.UpgradeAsync(release, (_, stage) =>
        {
            stages.Add(stage);
            return Task.CompletedTask;
        }));
        Assert.Contains(baseline, stages);
        Assert.Equal(["Meresoft.SeoGeoAudit.IgnoreRules", "Meresoft.SeoGeoAudit.IgnoreRuleHistory"], stages.Skip(stages.IndexOf(baseline) + 1));
        Assert.Equal(0, await database.UpgradeAsync(stages.Last()));
        await using var host = new TestHost { ConfigureDatabase = o => o.UseSqlServer(database.Connection) };
        using var client = host.CreateClient();
        await using var db = database.Context();
        var rule = await db.Set<Data.IgnoreRule>().SingleAsync();
        Assert.Equal("Before upgrade", rule.Reason);
        Assert.Null(rule.RestoredAtUtc);
        Assert.Null(rule.RestoredByUserId);
        Assert.Equal(75m, (await db.AuditSnapshots.SingleAsync()).HealthScore);
        Assert.Equal("{\"saved\":true}", (await db.AuditSettings.SingleAsync()).ValueJson);
        Assert.Equal("{\"old\":1}", (await db.AuditFixLogs.SingleAsync()).BeforeJson);
        var ids = await db.AuditRuns.Select(r => r.Id).ToListAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var current = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
            .RunAsync(new AuditOptions { Full = true, SiteId = 1, OnlyChecks = ["onpage.title.exists"] });
        ids.Add(current.Id);
        var versions = new List<int>();
        foreach (var id in ids)
        {
            var url = $"{TestHost.Api}/runs/{id}";
            client.DefaultRequestHeaders.Authorization = new("Bearer", "reader");
            var run = await client.GetFromJsonAsync<JsonElement>(url);
            versions.Add(run.GetProperty("scoreVersion").GetInt32());
            if (id != current.Id) Assert.Equal(75m, run.GetProperty("healthScore").GetDecimal());
            client.DefaultRequestHeaders.Authorization = new("Bearer", "other");
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        }
        Assert.Equal([1, 2, 3, 4], versions.Order());
    }
}
