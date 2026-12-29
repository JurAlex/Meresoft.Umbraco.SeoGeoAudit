using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Xunit;
using static System.Net.HttpStatusCode;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class IgnoredFindingsTests
{
    private const string Rules = TestHost.Api + "/ignored";
    private const string Check = "onpage.h1.exists";

    private static async Task<(Guid Run, JsonElement[] Rows, decimal Score)> AuditAsync(TestHost host, HttpClient client)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().RunAsync(
            new AuditOptions { Full = true, SiteId = 1, OnlyChecks = [Check, "onpage.title.exists"] });
        return (run.Id, await RowsAsync(client, run.Id), run.HealthScore);
    }

    private static async Task<JsonElement[]> RowsAsync(HttpClient client, Guid run) =>
        [.. (await client.GetFromJsonAsync<JsonElement>($"{TestHost.Api}/runs/{run}/results?checkId={Check}&sort=url&pageSize=50"))
            .GetProperty("items").EnumerateArray()];

    private static object Rule((Guid Run, JsonElement[] Rows, decimal) audit, int row, string scope, string reason = "Accepted by the owner", string? until = null) =>
        new { runId = audit.Run, resultId = audit.Rows[row].GetProperty("id").GetGuid(), scope, reason, until };

    private static string[] Statuses(JsonElement[] rows) => [.. rows.Select(r => r.GetProperty("status").GetString()!)];

    [Fact]
    public async Task APageRuleAppliesFromTheNextAuditAndCanBeRemoved()
    {
        await using var host = new TestHost { HasHeading = false };
        using var client = host.CreateClient();
        var before = await AuditAsync(host, client);
        Assert.Equal(["Failed", "Failed", "Failed"], Statuses(before.Rows));
        Assert.Equal(Created, (await client.PostAsJsonAsync(Rules, Rule(before, 0, "Page"))).StatusCode);

        // The stored report keeps its content.
        Assert.Equal(["Failed", "Failed", "Failed"], Statuses(await RowsAsync(client, before.Run)));
        var after = await AuditAsync(host, client);
        Assert.Equal(["NotApplicable", "Failed", "Failed"], Statuses(after.Rows));
        Assert.Contains("Accepted by the owner", after.Rows[0].GetProperty("message").GetString());
        Assert.True(after.Score > before.Score);

        var rule = Assert.Single((await client.GetFromJsonAsync<JsonElement>(Rules)).EnumerateArray());
        Assert.Equal(1, rule.GetProperty("documentId").GetInt32());
        Assert.Equal(NoContent, (await client.DeleteAsync($"{Rules}/{rule.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(["Failed", "Failed", "Failed"], Statuses((await AuditAsync(host, client)).Rows));
    }

    [Fact]
    public async Task ATypeRuleCoversEveryPageOfTheTypeAndASiteRuleItsSiteOnly()
    {
        await using var host = new TestHost { HasHeading = false, MultiSite = true, SharedHost = true };
        using var client = host.CreateClient();
        var first = await AuditAsync(host, client);
        Assert.Equal(Created, (await client.PostAsJsonAsync(Rules, Rule(first, 0, "DocumentType"))).StatusCode);
        var typed = await AuditAsync(host, client);
        Assert.Contains("NotApplicable", Statuses(typed.Rows));
        Assert.Contains("Failed", Statuses(typed.Rows));
        var open = Array.FindIndex(typed.Rows, r => r.GetProperty("status").GetString() == "Failed");
        Assert.Equal(Created, (await client.PostAsJsonAsync(Rules, Rule(typed, open, "Site"))).StatusCode);
        // Two roots share the host and the report. The rules belong to the first one.
        var rows = (await AuditAsync(host, client)).Rows;
        Assert.Contains(rows, r => r.GetProperty("documentId").GetInt32() == 3);
        Assert.All(rows, r => Assert.Equal(r.GetProperty("documentId").GetInt32() == 3 ? "Failed" : "NotApplicable", r.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task ExpiredRulesNoLongerApply()
    {
        await using var host = new TestHost { HasHeading = false };
        using var client = host.CreateClient();
        var audit = await AuditAsync(host, client);
        var tomorrow = DateTime.UtcNow.Date.AddDays(1).ToString("yyyy-MM-dd");
        Assert.Equal(Created, (await client.PostAsJsonAsync(Rules, Rule(audit, 0, "Page", until: tomorrow))).StatusCode);
        Assert.Contains("NotApplicable", Statuses((await AuditAsync(host, client)).Rows));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Data.AuditDbContext>();
        foreach (var rule in db.Set<Data.IgnoreRule>()) rule.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
        Assert.DoesNotContain("NotApplicable", Statuses((await AuditAsync(host, client)).Rows));
    }

    [Fact]
    public async Task APageAuditAppliesRulesAsWell()
    {
        await using var host = new TestHost { HasHeading = false };
        using var client = host.CreateClient();
        await client.PostAsJsonAsync(Rules, Rule(await AuditAsync(host, client), 0, "Page"));
        var page = await (await client.PostAsync(TestHost.Api + "/page/1?culture=en-US", null)).Content.ReadFromJsonAsync<JsonElement>();
        var row = page.GetProperty("results").EnumerateArray().Single(r => r.GetProperty("checkId").GetString() == Check);
        Assert.Equal("NotApplicable", row.GetProperty("status").GetString());
    }

    [Fact]
    public async Task InvalidRulesAreRejected()
    {
        await using var host = new TestHost { HasHeading = false };
        using var client = host.CreateClient();
        var audit = await AuditAsync(host, client);
        Assert.Equal(BadRequest, (await client.PostAsJsonAsync(Rules, Rule(audit, 0, "Page", " "))).StatusCode);
        Assert.Equal(BadRequest, (await client.PostAsJsonAsync(Rules, Rule(audit, 0, "Page", new string('x', 501)))).StatusCode);
        Assert.Equal(BadRequest, (await client.PostAsJsonAsync(Rules, Rule(audit, 0, "Page", until: "2020-01-01"))).StatusCode);
        Assert.Equal(BadRequest, (await client.PostAsJsonAsync(Rules, Rule(audit, 0, "Everything"))).StatusCode);
        Assert.Equal(NotFound, (await client.PostAsJsonAsync(Rules, new { runId = audit.Run, resultId = Guid.NewGuid(), scope = "Page", reason = "x" })).StatusCode);
        var passed = (await client.GetFromJsonAsync<JsonElement>($"{TestHost.Api}/runs/{audit.Run}/results?status=Passed"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(BadRequest, (await client.PostAsJsonAsync(Rules, new { runId = audit.Run, resultId = passed, scope = "Page", reason = "x" })).StatusCode);
    }

    [Fact]
    public async Task AStartNodeInsideASiteAllowsRulesForItsPagesOnly()
    {
        await using var host = new TestHost { HasHeading = false };
        using var admin = host.CreateClient();
        var audit = await AuditAsync(host, admin);
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "member");
        host.SignIn(true, 2);
        Assert.Equal(Created, (await client.PostAsJsonAsync(Rules, Rule(audit, 1, "Page"))).StatusCode);
        foreach (var scope in new[] { "DocumentType", "Site" })
            Assert.Equal(Forbidden, (await client.PostAsJsonAsync(Rules, Rule(audit, 1, scope))).StatusCode);
        Assert.Equal(NotFound, (await client.PostAsJsonAsync(Rules, Rule(audit, 0, "Page"))).StatusCode);
        // The rule of another page is neither listed nor removable.
        Assert.Equal(Created, (await admin.PostAsJsonAsync(Rules, Rule(audit, 0, "Page"))).StatusCode);
        Assert.Equal(2, Assert.Single((await client.GetFromJsonAsync<JsonElement>(Rules)).EnumerateArray()).GetProperty("documentId").GetInt32());
        var other = (await admin.GetFromJsonAsync<JsonElement>(Rules)).EnumerateArray().Single(r => r.GetProperty("documentId").GetInt32() == 1);
        Assert.Equal(NotFound, (await client.DeleteAsync($"{Rules}/{other.GetProperty("id").GetGuid()}")).StatusCode);
    }

    /// <summary>Two roots share the domain, so a finding of the domain belongs to the owners of both.</summary>
    [Fact]
    public async Task AFindingOfASharedDomainNeedsAccessToEveryRoot()
    {
        await using var host = new TestHost { HasHeading = false, MultiSite = true, SharedHost = true };
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "member");
        host.SignIn(true, 1);
        var page = await (await client.PostAsync(TestHost.Api + "/page/1?culture=en-US", null)).Content.ReadFromJsonAsync<JsonElement>();
        var rows = page.GetProperty("results").EnumerateArray().Where(r => r.GetProperty("status").GetString() == "Failed").ToArray();
        object Of(JsonElement row) => new { runId = row.GetProperty("auditRunId").GetGuid(), resultId = row.GetProperty("id").GetGuid(), scope = "Site", reason = "x" };
        var domain = rows.First(r => Engine.CheckScopes.For(r.GetProperty("checkId").GetString()!) == Engine.CheckScope.Domain);
        Assert.Equal(Forbidden, (await client.PostAsJsonAsync(Rules, Of(domain))).StatusCode);
        // A finding of the pages stays within the user's own root.
        Assert.Equal(Created, (await client.PostAsJsonAsync(Rules, Of(rows.Single(r => r.GetProperty("checkId").GetString() == Check)))).StatusCode);

        host.SignIn(true, 1, 3);
        Assert.Equal(Created, (await client.PostAsJsonAsync(Rules, Of(domain))).StatusCode);
        // The other root's owner sees the rule that affects them but cannot remove it alone.
        host.SignIn(true, 3);
        var rule = Assert.Single((await client.GetFromJsonAsync<JsonElement>(Rules)).EnumerateArray());
        Assert.False(rule.GetProperty("canRemove").GetBoolean());
        Assert.Equal(NotFound, (await client.DeleteAsync($"{Rules}/{rule.GetProperty("id").GetGuid()}")).StatusCode);
        host.SignIn(true, 1, 3);
        Assert.Equal(NoContent, (await client.DeleteAsync($"{Rules}/{rule.GetProperty("id").GetGuid()}")).StatusCode);

        // The other roots of an unpublished site are unknown, so only access to all sites is enough.
        var orphan = Guid.NewGuid();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Data.AuditDbContext>();
        db.Add(new Data.IgnoreRule { Id = orphan, RootId = 2, CheckId = "tech.robots.exists", Reason = "x", CreatedBy = "x" });
        await db.SaveChangesAsync();
        host.SignIn(true, 2);
        Assert.Equal(NotFound, (await client.DeleteAsync($"{Rules}/{orphan}")).StatusCode);
        host.SignIn(true, -1);
        Assert.Equal(NoContent, (await client.DeleteAsync($"{Rules}/{orphan}")).StatusCode);
    }
}
