using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class DiffTests
{
    private static TestHost Host(SqlServerDatabase? database = null) =>
        new() { ConfigureDatabase = database == null ? null : o => o.UseSqlServer(database.Connection) };

    private sealed record Finding(string Check, string? Url, int? Document, int? Site, string? Culture, AuditStatus Status);

    private static async Task<Guid> AddAsync(AuditDbContext db, IEnumerable<Finding> findings)
    {
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, Status = AuditRunStatus.Completed, SiteId = 1 });
        foreach (var f in findings)
        {
            var row = new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = id, CheckId = f.Check, PageUrl = f.Url, DocumentId = f.Document, Status = f.Status };
            db.Add(row);
            if (f.Site is int site) db.Add(new ResultScope(row.Id, id, site, f.Culture!));
        }
        await db.SaveChangesAsync();
        return id;
    }

    [Fact]
    public async Task OnlyVerifiedPassResolvesFailure()
    {
        await using var host = Host();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var rows = Enum.GetValues<AuditStatus>().Select(s => new Finding(s.ToString(), "/", 1, 1, "en", s)).ToArray();
        var empty = await AddAsync(db, []);
        var failed = await AddAsync(db, rows.Select(r => r with { Status = AuditStatus.Failed })
            .Append(new Finding("outside", "/", 1, 1, "fr", AuditStatus.Failed)));
        var outcomes = await AddAsync(db, rows);
        Assert.Empty((await service.DiffAsync(empty, outcomes, 10, 5)).Entries);
        Assert.Equal(0, (await service.DiffAsync(empty, await AddAsync(db, []))).TotalEntries);
        var diff = await service.DiffAsync(failed, outcomes);
        Assert.Equal(1, diff.ResolvedIssues);
        Assert.Equal(7, diff.TotalEntries);
        Assert.Single(diff.Entries, x => x.Change == "Unverified" && x.CurrentStatus == AuditStatus.Ignored);
        Assert.Equal((3, 1, 1, 1), (diff.Unverified, diff.OutOfScope, diff.NotApplicable, diff.PersistentIssues));
        Assert.Single(diff.Entries, x => x.Change == "OutOfScope" && x.CheckId == "outside");
        var reverse = await service.DiffAsync(outcomes, failed);
        Assert.Equal((1, 5), (reverse.NewIssues, reverse.WithoutBaseline));
        Assert.Equal(5, reverse.Entries.Count(x => x.Change == "WithoutBaseline"));
    }

    private static (int Added, int Resolved, int Persistent, HashSet<(string, string?, AuditStatus, AuditStatus)> Entries) Expected(
        IEnumerable<Finding> before, IEnumerable<Finding> after)
    {
        static Dictionary<Finding, AuditStatus> Index(IEnumerable<Finding> rows) => rows.GroupBy(f => f with { Status = default })
            .ToDictionary(g => g.Key, g => g.Any(f => f.Status == AuditStatus.Failed) ? AuditStatus.Failed : g.Min(f => f.Status));
        var (previous, current) = (Index(before), Index(after));
        int added = 0, resolved = 0, persistent = 0;
        var entries = new HashSet<(string, string?, AuditStatus, AuditStatus)>();
        foreach (var key in previous.Keys.Union(current.Keys))
        {
            var from = previous.GetValueOrDefault(key, AuditStatus.Skipped);
            var to = current.GetValueOrDefault(key, AuditStatus.Skipped);
            if (from != AuditStatus.Failed && to != AuditStatus.Failed) continue;
            if (from == AuditStatus.Failed && to == AuditStatus.Failed) persistent++;
            else if (from == AuditStatus.Failed && to == AuditStatus.Passed) resolved++;
            else if (from == AuditStatus.Passed && to == AuditStatus.Failed) added++;
            entries.Add((key.Check, key.Culture == null ? key.Url
                : $"{key.Url}#site={key.Site}&document={key.Document}&culture={Uri.EscapeDataString(key.Culture)}", from, to));
        }
        return (added, resolved, persistent, entries);
    }

    private static Finding[] Random(Random random, int count) =>
        [.. Enumerable.Range(0, count).Select(_ =>
        {
            var page = random.Next(6);
            var scoped = random.Next(4) > 0;
            return new Finding("check." + random.Next(4), page == 0 ? null : $"https://site.test/{page}", page == 0 ? null : page,
                scoped ? random.Next(1, 3) : null, scoped ? random.Next(2) == 0 ? "en-US" : "fr-FR" : null, (AuditStatus)random.Next(5));
        })];

    [Fact]
    public Task ComparisonMatchesReference() => MatchAsync(null);

    [SqlServerFact]
    public async Task ComparisonMatchesReferenceOnSqlServer()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await MatchAsync(database);
    }

    private static async Task MatchAsync(SqlServerDatabase? database)
    {
        await using var host = Host(database);
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var random = new Random(20261229);
        for (var round = 0; round < 12; round++)
        {
            var (before, after) = (Random(random, 15 * round), Random(random, 120));
            var (from, to) = (await AddAsync(db, before), await AddAsync(db, after));
            var expected = Expected(before, after);
            var diff = await service.DiffAsync(from, to);
            Assert.Equal((expected.Added, expected.Resolved, expected.Persistent), (diff.NewIssues, diff.ResolvedIssues, diff.PersistentIssues));
            Assert.Equal(expected.Entries.Count, diff.TotalEntries);
            Assert.Equal(expected.Entries, diff.Entries.Select(e => (e.CheckId, e.PageUrl, e.PreviousStatus, e.CurrentStatus)).ToHashSet());

            // Pages neither overlap nor lose entries.
            var paged = new List<DiffEntry>();
            for (var skip = 0; skip < diff.TotalEntries; skip += 7) paged.AddRange((await service.DiffAsync(from, to, skip, 7)).Entries);
            Assert.Equal(diff.Entries.Select(e => (e.CheckId, e.PageUrl)), paged.Select(e => (e.CheckId, e.PageUrl)));
        }
    }

    [Fact]
    public Task ComparisonIsPagedAndReportsDifferentAreas() => PagesAsync(null);

    [SqlServerFact]
    public async Task ComparisonIsPagedOnSqlServer()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await PagesAsync(database);
    }

    private static async Task PagesAsync(SqlServerDatabase? database)
    {
        await using var host = Host(database);
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        Finding[] Pages(AuditStatus status, int count = 250) =>
            [.. Enumerable.Range(1, count).Select(i => new Finding("onpage.h1.exists", $"https://site.test/{i}", i, 1, "en-US", status))];
        var good = await AddAsync(db, Pages(AuditStatus.Passed));
        var bad = await AddAsync(db, Pages(AuditStatus.Failed));
        var small = await AddAsync(db, Pages(AuditStatus.Failed, 249));

        async Task<JsonElement> Diff(Guid run, string query = "") =>
            await client.GetFromJsonAsync<JsonElement>($"{TestHost.Api}/runs/{run}/diff/{good}{query}");
        var first = await Diff(bad);
        Assert.Equal(250, first.GetProperty("newIssues").GetInt32());
        Assert.Equal(250, first.GetProperty("totalEntries").GetInt32());
        Assert.Equal(200, first.GetProperty("entries").GetArrayLength());
        Assert.False(first.GetProperty("differentScopes").GetBoolean());
        var second = await Diff(bad, "?page=2");
        Assert.Equal(250, second.GetProperty("newIssues").GetInt32());
        Assert.Equal(50, second.GetProperty("entries").GetArrayLength());
        Assert.True((await Diff(small)).GetProperty("differentScopes").GetBoolean());
        foreach (var query in new[] { "?page=0", "?pageSize=0", "?pageSize=201" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{TestHost.Api}/runs/{bad}/diff/{good}{query}")).StatusCode);
    }
}
