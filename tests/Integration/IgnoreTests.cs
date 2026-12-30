using Microsoft.EntityFrameworkCore;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class IgnoreTests
{
    private const string Rules = TestHost.Api + "/ignores";
    private const string Runs = TestHost.Api + "/runs/";

    [Fact]
    public void ExpiryIsExclusiveAndRestorationPreservesEarlierDecisions()
    {
        var now = DateTime.UtcNow;
        var rule = new IgnoreRule(Guid.NewGuid(), 1, "content.thin", "site", null, null, "Approved",
            5, now.AddMinutes(-1), now);
        Assert.True(rule.Active(now.AddTicks(-1)));
        Assert.False(rule.Active(now));
        Assert.False((rule with { UntilUtc = null, RestoredUtc = now }).Active(now));
    }

    [Theory]
    [InlineData("page", 1)]
    [InlineData("documentType", 3)]
    [InlineData("site", 3)]
    public async Task DecisionsAreProspectiveAndKeepEvidenceAndBlockers(string area, int count)
    {
        await using var host = new TestHost { HasTitle = true };
        using var client = host.CreateClient();
        async Task<AuditRun> Run()
        {
            await using var scope = host.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
                .RunAsync(new AuditOptions { Full = true, SiteId = 1, OnlyChecks = ["content.thin", "onpage.title.exists"] });
        }
        async Task<RunResultDto[]> Rows(Guid run, string status) =>
            (await client.GetFromJsonAsync<PageResponse<RunResultDto>>($"{Runs}{run}/results?status={status}"))!.Items.ToArray();
        var before = await Run();
        var original = (await Rows(before.Id, "Failed"))[0];
        var input = new { resultId = original.Id, scope = area, reason = "Approved", untilUtc = DateTime.UtcNow.AddDays(1) };
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Rules, input)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "settings");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Rules + "?siteId=3")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Rules, input with { untilUtc = DateTime.UtcNow.AddHours(-1) })).StatusCode);
        var created = await client.PostAsJsonAsync(Rules, input);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Rules, input)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "integration");
        await File.WriteAllTextAsync(host.Robots, "User-agent: *\nDisallow: /\n");
        var after = await Run();
        var ignored = await Rows(after.Id, "Ignored");
        Assert.Equal(count, ignored.Length);
        Assert.All(ignored, row => Assert.Equal("Failed", row.OriginalStatus));
        Assert.Contains(ignored, row => row.DocumentId == original.DocumentId && row.Message == original.Message);
        Assert.Equal(3, (await Rows(before.Id, "Failed")).Length);
        Assert.Equal(30, after.HealthScore);
        Assert.Contains("Ignored failures", await client.GetStringAsync($"{Runs}{after.Id}/export?format=md"));
        var restore = Rules + $"/{id}/restore?siteId=1";
        (await client.PostAsync(restore, null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(restore, null)).StatusCode);
        var history = await client.GetFromJsonAsync<JsonElement>(Rules + "?siteId=1");
        Assert.False(history[0].GetProperty("active").GetBoolean());
        Assert.True(history[0].GetProperty("rule").GetProperty("restoredBy").GetInt32() >= 0);
        Assert.Empty(await Rows((await Run()).Id, "Ignored"));
    }

    [SqlServerFact]
    public async Task SiteSnapshotDoesNotIgnoreTheNeighbour()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await using var host = new TestHost { ConfigureDatabase = db => db.UseSqlServer(database.Connection) };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var now = DateTime.UtcNow;
        var rule = new IgnoreRule(Guid.NewGuid(), 1, "content.thin", "site", null, null, "Approved",
            5, now.AddMinutes(-1), now.AddMinutes(1));
        db.Add(new AuditSetting { Id = rule.Id, SiteId = 1, Key = IgnoreRule.Prefix + rule.Id,
            ValueJson = JsonSerializer.Serialize(rule), UpdatedAtUtc = now });
        await db.SaveChangesAsync();
        var snapshot = await IgnoredFindings.SnapshotAsync(db, new AuditRun { StartedAtUtc = now }, default);
        Assert.Equal(AuditStatus.Ignored, snapshot.Apply(AuditStatus.Failed, rule.CheckId, 1, 1, "landing"));
        Assert.Equal(AuditStatus.Failed, snapshot.Apply(AuditStatus.Failed, rule.CheckId, 3, 1, "landing"));
        Assert.Equal(AuditStatus.Error, snapshot.Apply(AuditStatus.Error, rule.CheckId, 1, 1, "landing"));
    }
}
