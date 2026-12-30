using System.Collections.Concurrent;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>One cause must give one finding across page status, sitemap, link and canonical checks.</summary>
public sealed class MissingChecksTests
{
    private static readonly string[] Related =
    [
        "tech.http.page-status", "tech.http.status-4xx", "tech.http.status-5xx", "tech.http.redirect-chain",
        "onpage.links.broken-internal", "tech.canonical.target", "tech.canonical.self", "tech.meta-robots.noindex"
    ];

    private readonly ConcurrentQueue<string> requests = [];

    /// <summary>Serves the given pages. A number is a status, a value with "→" is a redirect and the rest is HTML.</summary>
    private TestHost Site(Dictionary<string, string> pages, Action<Abstractions.Models.Configuration.SeoGeoAuditOptions>? setup = null) => new()
    {
        OptionsSetup = setup,
        // The production client leaves redirects to the audit.
        ServicesSetup = services => services.AddHttpClient("SeoGeoAudit")
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false }),
        ObserveRequest = async (context, next) =>
        {
            var path = context.Request.Path.Value!;
            if (path.StartsWith("/umbraco", StringComparison.Ordinal)) { await next(context); return; }
            requests.Enqueue($"{context.Request.Method} {path}");
            if (!pages.TryGetValue(path, out var page))
            {
                if (path is "/sitemap.xml" or "/robots.txt" or "/") { await next(context); return; }
                page = path.TrimStart('/') is "1" or "2" or "3" ? "" : "404";
            }
            if (int.TryParse(page, out var status)) { context.Response.StatusCode = status; return; }
            if (page.StartsWith('→')) { context.Response.Redirect(page[1..]); return; }
            context.Response.ContentType = "text/html";
            if (context.Request.Method != "HEAD")
                await context.Response.WriteAsync(page.Contains("canonical") ? page : $"<link rel=canonical href='{path}'>{page}");
        }
    };

    private static async Task<List<AuditRunCheckResult>> AuditAsync(TestHost host, params string[] except)
    {
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
            .RunAsync(new AuditOptions { Full = true, OnlyChecks = [.. Related.Except(except)] });
        Assert.Equal(AuditRunStatus.Completed, run.Status);
        return await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRunCheckResults.AsNoTracking().ToListAsync();
    }

    private static string[] Failures(IEnumerable<AuditRunCheckResult> rows) => rows.Where(r => r.Status == AuditStatus.Failed)
        .Select(r => $"{r.CheckId} {r.DocumentId}".TrimEnd()).Order(StringComparer.Ordinal).ToArray();

    private static AuditStatus Status(IEnumerable<AuditRunCheckResult> rows, string check, int? page = null) =>
        rows.Single(r => r.CheckId == check && r.DocumentId == page).Status;

    [Theory]
    [InlineData("404")]
    [InlineData("500")]
    public async Task BrokenPageIsReportedOnce(string status)
    {
        await using var host = Site(new() { ["/1"] = "<a href='/2'>x</a>", ["/2"] = status, ["/3"] = "<a href='/2/'>x</a><link rel=canonical href='/2'>", ["/2/"] = status });
        var rows = await AuditAsync(host);
        // The canonical of page 3 leads to another page, whatever that page answers.
        Assert.Equal(["tech.canonical.self 3", "tech.http.page-status 2"], Failures(rows));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, "onpage.links.broken-internal", 1));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, "onpage.links.broken-internal", 3));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, "tech.canonical.target", 3));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, status == "404" ? "tech.http.status-4xx" : "tech.http.status-5xx"));
    }

    [Fact]
    public async Task NothingIsHiddenWithoutThePageCheck()
    {
        await using var host = Site(new() { ["/1"] = "<a href='/2'>x</a>", ["/2"] = "404" });
        Assert.Equal(["onpage.links.broken-internal 1", "tech.http.status-4xx"], Failures(await AuditAsync(host, "tech.http.page-status")));
    }

    [Fact]
    public async Task ExcludedPageIsReportedByTheSitemapCheck()
    {
        await using var host = Site(new() { ["/2"] = "404" }, o => o.Scope.ExcludePaths = ["/2"]);
        Assert.Equal(["tech.http.status-4xx"], Failures(await AuditAsync(host)));
    }

    [Fact]
    public async Task RedirectLoopIsReportedOnce()
    {
        await using var host = Site(new() { ["/2"] = "→/loop", ["/loop"] = "→/2" });
        var rows = await AuditAsync(host, "tech.http.status-4xx", "tech.http.status-5xx");
        Assert.Equal(["tech.http.page-status 2"], Failures(rows));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, "tech.http.redirect-chain", 2));
    }

    [Fact]
    public async Task SharedBrokenLinkIsRequestedOnce()
    {
        const string links = "<a href='/gone'>x</a><a href='/file.pdf'>x</a>";
        await using var host = Site(new() { ["/1"] = links, ["/2"] = links, ["/3"] = links, ["/file.pdf"] = "200" });
        var rows = await AuditAsync(host);
        Assert.Equal(["onpage.links.broken-internal 1", "onpage.links.broken-internal 2", "onpage.links.broken-internal 3"], Failures(rows));
        var sent = requests.ToArray();
        Assert.Single(sent, "HEAD /gone");
        Assert.Single(sent, "GET /gone");
        Assert.Single(sent, "HEAD /file.pdf");
        Assert.DoesNotContain("GET /file.pdf", sent);
    }

    [Theory]
    [InlineData("404")]
    [InlineData("→/1")]
    [InlineData("<meta name=robots content=noindex><link rel=canonical href='/target'>")]
    public async Task UnusableCanonicalIsReportedOnceAndReadOnce(string target)
    {
        const string page = "<link rel=canonical href='/target'>";
        await using var host = Site(new() { ["/2"] = page, ["/3"] = page, ["/target"] = target });
        var rows = await AuditAsync(host);
        Assert.Equal(["tech.canonical.target 2", "tech.canonical.target 3"], Failures(rows));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, "tech.canonical.self", 2));
        Assert.Single(requests, "GET /target");
        requests.Clear();
        await using var alone = Site(new() { ["/2"] = page, ["/3"] = page, ["/target"] = target });
        Assert.Equal(["tech.canonical.self 2", "tech.canonical.self 3"], Failures(await AuditAsync(alone, "tech.canonical.target")));
    }

    [Theory]
    [InlineData("/2")]
    [InlineData("/target")]
    public async Task DuplicateCanonicalHasOneOwner(string second)
    {
        var html = $"<link rel=canonical href='/2'><link rel=canonical href='{second}'>";
        await using var host = Site(new() { ["/2"] = html });
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var run = await service.RunAsync(new AuditOptions { Full = true,
            OnlyChecks = ["tech.canonical.self", "tech.canonical.conflict", "tech.canonical.target"] });
        Assert.Equal(1, run.FailedChecks);
        Assert.Equal(85.71m, run.HealthScore);
        Assert.Single(requests, "GET /2");
        Assert.DoesNotContain("GET /target", requests);
        var page = await service.AuditPageAsync(2, "en-US");
        var rows = page.Results.Where(r => r.CheckId.StartsWith("tech.canonical.")).ToList();
        Assert.Equal(["tech.canonical.conflict 2"], Failures(rows));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, "tech.canonical.self", 2));
        Assert.Equal(AuditStatus.NotApplicable, Status(rows, "tech.canonical.target", 2));
        Assert.Equal(AuditSeverity.Critical, Assert.Single(rows, r => r.Status == AuditStatus.Failed).Severity);
        await using var alone = Site(new() { ["/2"] = html });
        Assert.Equal(["tech.canonical.self 2"], Failures(await AuditAsync(alone)));
    }

    [Fact]
    public async Task WorkingCanonicalToAnotherPageIsReportedBySelf()
    {
        await using var host = Site(new() { ["/2"] = "<link rel=canonical href='/3'>" });
        var rows = await AuditAsync(host);
        Assert.Equal(["tech.canonical.self 2"], Failures(rows));
        Assert.Equal(AuditStatus.Passed, Status(rows, "tech.canonical.target", 2));
    }

    [Fact]
    public async Task HealthySiteGetsNoExtraRequests()
    {
        await using var host = Site([]);
        Assert.Empty(Failures(await AuditAsync(host)));
        // The page itself, the sitemap and redirect checks.
        Assert.Equal(3, requests.Count(r => r is "GET /1" or "GET /2" or "GET /3"));
    }

    [Fact]
    public async Task SinglePageAuditReportsItsOwnStatusOnce()
    {
        await using var host = Site(new() { ["/2"] = "404", ["/3"] = "404" });
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var page = await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().AuditPageAsync(2, "en-US");
        Assert.Equal(AuditStatus.Failed, page.Results.Single(r => r.CheckId == "tech.http.page-status").Status);
        // Page 3 is not audited here, so the sitemap check still reports it.
        var sitemap = page.Results.Single(r => r.CheckId == "tech.http.status-4xx");
        Assert.Equal(["/3"], Violations.Read(sitemap.DetailsJson)!.Items.Select(i => new Uri(i.Target).AbsolutePath));
    }
}
