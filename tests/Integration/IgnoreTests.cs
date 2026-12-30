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
    private const string Rules = TestHost.Api + "/ignored";
    private const string Runs = TestHost.Api + "/runs/";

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
        var input = new { runId = before.Id, resultId = original.Id, scope = char.ToUpperInvariant(area[0]) + area[1..], reason = "Approved", until = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1) };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Rules, input with { until = input.until.AddDays(-3) })).StatusCode);
        var created = await client.PostAsJsonAsync(Rules, input);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await File.WriteAllTextAsync(host.Robots, "User-agent: *\nDisallow: /\n");
        var after = await Run();
        var ignored = await Rows(after.Id, "Ignored");
        Assert.Equal(count, ignored.Length);
        Assert.All(ignored, row => Assert.Equal("Failed", row.OriginalStatus));
        Assert.Contains(ignored, row => row.DocumentId == original.DocumentId && row.Message!.EndsWith(original.Message!, StringComparison.Ordinal));
        Assert.Equal(3, (await Rows(before.Id, "Failed")).Length);
        Assert.Equal(30, after.HealthScore);
        Assert.Contains("Ignored failures", await client.GetStringAsync($"{Runs}{after.Id}/export?format=md"));
        (await client.DeleteAsync(Rules + "/" + id)).EnsureSuccessStatusCode();
        var history = await client.GetFromJsonAsync<JsonElement>(Rules);
        Assert.True(history[0].GetProperty("restoredByUserId").GetInt32() >= 0);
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
        var rule = new IgnoreRule { Id = Guid.NewGuid(), RootId = 1, CheckId = "content.thin", Reason = "Approved",
            CreatedBy = "Owner", CreatedAtUtc = now.AddMinutes(-1), ExpiresAtUtc = now.AddMinutes(1) };
        db.Add(rule);
        await db.SaveChangesAsync();
        var snapshot = await IgnoredFindings.LoadAsync(db, default, now);
        Assert.Empty((await IgnoredFindings.LoadAsync(db, default, rule.ExpiresAtUtc)).Ids);
        rule.RestoredAtUtc = now.AddSeconds(1);
        await db.SaveChangesAsync();
        Assert.Empty((await IgnoredFindings.LoadAsync(db, default, rule.RestoredAtUtc)).Ids);
        Assert.Contains(rule.Id, (await IgnoredFindings.LoadAsync(db, default, now)).Ids);
        Assert.Equal(AuditStatus.Ignored, snapshot.Apply(CheckResult.Fail("x"), rule.CheckId, 1, "landing", 1).Status);
        Assert.Equal(AuditStatus.Failed, snapshot.Apply(CheckResult.Fail("x"), rule.CheckId, 3, "landing", 1).Status);
        Assert.Equal(AuditStatus.Error, snapshot.Apply(CheckResult.Error("x"), rule.CheckId, 1, "landing", 1).Status);
    }
}
