using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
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
            .Where(c => CheckScopes.For(c.Id) != CheckScope.Installation && !CheckScopes.AfterCrawl(c.Id)).Select(c => c.Id);
        Assert.Equal(expected, page.Results.Select(r => r.CheckId));
        Assert.Equal(page.Results.Count, await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRunCheckResults.CountAsync());
    }

    private const string Page = TestHost.Api + "/page/";

    // Requests for every page except the audited ones wait until the test opens the gate.
    private static TestHost Gated(Task gate, params string[] audited) => new()
    {
        PageCount = 5, HasTitle = true,
        ObserveRequest = async (context, next) =>
        {
            var path = context.Request.Path.Value!;
            if (int.TryParse(path.AsSpan(1), out _) && !audited.Contains(path)) await gate.WaitAsync(context.RequestAborted);
            await next(context);
        }
    };

    private static async Task<Guid> StartAsync(HttpClient client, int id, CancellationToken ct)
    {
        using var response = await client.PostAsync($"{Page}{id}?culture=en-US&background=true", null, ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RunAuditResponse>(ct))!.RunId;
    }

    private static async Task<JsonElement> FinishedAsync(HttpClient client, int id, Guid run, CancellationToken ct)
    {
        while (true)
        {
            var report = await client.GetFromJsonAsync<JsonElement>($"{Page}{id}?culture=en-US&runId={run}", ct);
            if (report.GetProperty("status").GetString() != "Running") return report;
            await Task.Delay(50, ct);
        }
    }

    private static (string?, string?, string?)[] Outcomes(JsonElement report) => report.GetProperty("results").EnumerateArray()
        .Select(r => (r.GetProperty("checkId").GetString(), r.GetProperty("status").GetString(), r.GetProperty("message").GetString()))
        .Order().ToArray();

    [Fact]
    public async Task PageChecksAreAvailableWhileTheSitemapIsStillBeingRead()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = Gated(gate.Task, "/1");
        using var client = host.CreateClient();

        var run = await StartAsync(client, 1, ct);
        var partial = await client.GetFromJsonAsync<JsonElement>($"{Page}1?culture=en-US&runId={run}", ct);
        Assert.Equal("Running", partial.GetProperty("status").GetString());
        Assert.False(partial.GetProperty("hasScore").GetBoolean());
        Assert.Equal(0, partial.GetProperty("coverage").GetDecimal());
        var early = Outcomes(partial);
        Assert.Contains(early, r => r.Item1 == "onpage.title.exists" && r.Item2 == "Passed");
        Assert.DoesNotContain(early, r => CheckScopes.Deferred(r.Item1!));
        var progress = partial.GetProperty("progress");
        Assert.True(progress.GetProperty("canCancel").GetBoolean());
        // A background check that needs no other page may already be done.
        Assert.InRange(progress.GetProperty("processed").GetInt32(), early.Length, progress.GetProperty("planned").GetInt32() - 1);

        // A reopened widget finds the audit, but unfinished results never replace the latest report.
        var latest = await client.GetFromJsonAsync<JsonElement>($"{Page}1?culture=en-US", ct);
        Assert.Equal(run, latest.GetProperty("runningRunId").GetGuid());
        Assert.Empty(latest.GetProperty("results").EnumerateArray());
        Assert.Empty(latest.GetProperty("history").EnumerateArray());

        gate.SetResult();
        var finished = await FinishedAsync(client, 1, run, ct);
        Assert.Equal("Completed", finished.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, finished.GetProperty("runningRunId").ValueKind);
        Assert.Equal(JsonValueKind.Null, finished.GetProperty("progress").ValueKind);
        Assert.Equal(finished.GetProperty("results").GetArrayLength(), progress.GetProperty("planned").GetInt32());
        Assert.Equal(run, finished.GetProperty("history")[0].GetProperty("id").GetGuid());
        Assert.Subset(Outcomes(finished).ToHashSet(), early.ToHashSet());

        // The background audit gives the report and the score of the blocking one.
        using var response = await client.PostAsync(Page + "1?culture=en-US", null, ct);
        var blocking = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(Outcomes(blocking), Outcomes(finished));
        foreach (var name in new[] { "healthScore", "coverage", "scoreVersion" })
            Assert.Equal(blocking.GetProperty(name).GetDecimal(), finished.GetProperty(name).GetDecimal());
    }

    [Fact]
    public async Task NextPageAuditReplacesTheUnfinishedOneOfTheSameUser()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = Gated(gate.Task, "/1", "/2");
        using var client = host.CreateClient();
        var first = await StartAsync(client, 1, ct);
        var second = await StartAsync(client, 2, ct);
        var cancelled = await FinishedAsync(client, 1, first, ct);
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.False(cancelled.GetProperty("hasScore").GetBoolean());
        Assert.Empty(cancelled.GetProperty("history").EnumerateArray());
        gate.SetResult();
        Assert.Equal("Completed", (await FinishedAsync(client, 2, second, ct)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task CancelledPageAuditKeepsTheFirstResultsAndReleasesTheSite()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = Gated(gate.Task, "/1");
        using var client = host.CreateClient();
        var run = await StartAsync(client, 1, ct);
        var early = Outcomes(await client.GetFromJsonAsync<JsonElement>($"{Page}1?culture=en-US&runId={run}", ct));

        using (var response = await client.PostAsync($"{TestHost.Api}/runs/{run}/cancel", null, ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.False((await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("canCancel").GetBoolean());
        }
        var cancelled = await FinishedAsync(client, 1, run, ct);
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.Equal(early, Outcomes(cancelled));
        Assert.Equal(JsonValueKind.Null, cancelled.GetProperty("progress").ValueKind);

        gate.SetResult();
        var next = await StartAsync(client, 1, ct);
        Assert.Equal("Completed", (await FinishedAsync(client, 1, next, ct)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task BackgroundPageAuditReportsStartFailures()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        using (host.Services.GetRequiredService<SiteRunGate>().Enter(1))
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Page + "1?culture=en-US&background=true", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(Page + "1?culture=fr-FR&background=true", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "other");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(Page + "1?culture=en-US&background=true", null)).StatusCode);
    }

    [Fact]
    public void EveryCheckThatReadsManyAddressesIsDeferred()
    {
        string[] expected = ["content.duplicate", "geo.topic-depth", "onpage.description.unique", "onpage.links.broken-external", "onpage.links.broken-internal",
            "onpage.og.image", "onpage.title.unique",
            "perf.cls", "perf.fcp", "perf.inp", "perf.lcp", "perf.ttfb",
            "tech.http.status-4xx", "tech.http.status-5xx", "tech.sitemap.consistency", "tech.sitemap.index-bloat", "tech.url.trailing-slash"];
        using var host = new TestHost();
        using var client = host.CreateClient();
        using var scope = host.Services.CreateScope();
        Assert.Equal(expected, scope.ServiceProvider.GetRequiredService<IAuditCheckRegistry>().GetAll()
            .Select(c => c.Id).Where(CheckScopes.Deferred).Order(StringComparer.Ordinal));
    }

    private sealed record CheckRow(AuditStatus Status, string? Message);

    [Fact]
    public async Task QuickRequestsAreIndependentOfSitemapSizeAndHistoryIsSeparate()
    {
        async Task<string[]> Requests(int size)
        {
            var calls = new ConcurrentQueue<string>();
            await using var host = new TestHost
            {
                ObserveRequest = async (context, next) =>
                {
                    var path = context.Request.Path.Value!;
                    if (!path.StartsWith(TestHost.Api)) calls.Enqueue(path);
                    if (path == "/sitemap.xml")
                    {
                        var origin = $"{context.Request.Scheme}://{context.Request.Host}";
                        var urls = Enumerable.Range(1, size).Select(i => $"<url><loc>{origin}/{i}</loc></url>");
                        await context.Response.WriteAsync($"<urlset>{string.Concat(urls)}</urlset>");
                        return;
                    }
                    await next(context);
                }
            };
            using var client = host.CreateClient();
            var url = Page + "1?culture=en-US&mode=";
            using var response = await client.PostAsync(url + "Quick", null);
            response.EnsureSuccessStatusCode();
            var report = await client.GetFromJsonAsync<JsonElement>(url + "Quick");
            Assert.Equal("Quick", report.GetProperty("mode").GetString());
            var id = Assert.Single(report.GetProperty("history").EnumerateArray()).GetProperty("id").GetGuid();
            Assert.NotEmpty(report.GetProperty("results").EnumerateArray());
            Assert.All(report.GetProperty("results").EnumerateArray(), r =>
                Assert.True(CheckScopes.Quick(r.GetProperty("checkId").GetString()!)));
            Assert.Empty((await client.GetFromJsonAsync<JsonElement>(url + "Complete")).GetProperty("history").EnumerateArray());
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url + $"Complete&runId={id}")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(url + "invalid", null)).StatusCode);
            Assert.Contains("/1", calls);
            Assert.DoesNotContain("/sitemap.xml", calls);
            return calls.Order().ToArray();
        }
        Assert.Equal(await Requests(3), await Requests(2073));
    }
}
