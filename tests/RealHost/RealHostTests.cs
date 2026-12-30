using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Xunit;
using Xunit.Abstractions;

namespace SeoGeoAudit.RealHost;

[Collection("Live database")]
public sealed class RealHostTests(ITestOutputHelper output)
{
    private static readonly string Root = Path.GetFullPath("../../../../../", AppContext.BaseDirectory);

    [Fact]
    public async Task PreviousSchemaUpgradesAndReportsSurviveRestart()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var ct = limit.Token;
        if (Preview.IsSelected)
        {
            await Preview.VerifyAsync(Root, ct);
            return;
        }
        await using var database = new Database();
        foreach (var name in new[] { "SEOGEO_TEST_ADMIN", "SEOGEO_TEST_EDITOR", "SEOGEO_TEST_PASSWORD" })
            Database.Require(name);
        Assert.Equal("1", Database.Require("SEOGEO_REAL_RUNNING"));
        Assert.Equal("1", Database.Require("SEOGEO_TEST_KEEP"));
        var catalog = Database.Require("SEOGEO_TEST_CATALOG");
        Assert.Matches("^SeoGeoTest_[0-9a-f]{32}$", catalog);
        var sql = new SqlConnectionStringBuilder(database.Connection) { InitialCatalog = catalog };
        var home = new DirectoryInfo(Database.Require("SEOGEO_TEST_HOME"));
        Assert.True(home.Exists);
        var url = Database.Require("SEOGEO_TEST_URL");
        Assert.Equal("http://127.0.0.1:51873", url);
        output.WriteLine($"Real Umbraco fixture {catalog}, {home.FullName}, {url}");
        var environment = new Dictionary<string, string>
        {
            ["SEOGEO_TEST_URL"] = url,
            ["SEOGEO_TEST_HOME"] = home.FullName,
            ["SEOGEO_TEST_CATALOG"] = catalog,
            ["SEOGEO_REAL_RUNNING"] = "1"
        };

        ProcessStartInfo Command(string file, params string[] args)
        {
            var info = new ProcessStartInfo(file) { WorkingDirectory = Root, UseShellExecute = false };
            foreach (var arg in args) info.ArgumentList.Add(arg);
            foreach (var item in environment) info.Environment[item.Key] = item.Value;
            return info;
        }

        async Task RunAsync(ProcessStartInfo info)
        {
            using var process = Process.Start(info)!;
            try { await process.WaitForExitAsync(ct); }
            finally { if (!process.HasExited) process.Kill(true); }
            Assert.True(process.ExitCode == 0, $"{info.FileName} failed with code {process.ExitCode}");
        }

        async Task VerifyWebsiteAsync()
        {
            using var client = new HttpClient { BaseAddress = new Uri(url) };
            Assert.Contains("Sitemap:", await client.GetStringAsync("robots.txt", ct));
            var map = System.Xml.Linq.XDocument.Parse(await client.GetStringAsync("sitemap.xml", ct));
            var pages = map.Descendants().Where(n => n.Name.LocalName == "loc").Select(n => new Uri(n.Value)).ToHashSet();
            Assert.Equal(6, pages.Count);
            foreach (var path in pages)
            {
                Assert.Equal(client.BaseAddress.Authority, path.Authority);
                var html = await client.GetStringAsync(path, ct);
                Assert.Contains("<h1>", html);
            }
        }

        async Task WithSiteAsync(bool restart, Func<Task> verify)
        {
            using var http = new HttpClient { BaseAddress = new Uri(url) };
            if (restart)
            {
                var agent = Database.Require("SEOGEO_TEST_LAUNCH_AGENT");
                Assert.Matches(@"^gui/\d+/local\.meresoft\.seogeo\.preview$", agent);
                await RunAsync(Command("launchctl", "kickstart", "-k", agent));
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(1000, ct);
                    try { if ((await http.GetAsync("/__fixture/ready", ct)).IsSuccessStatusCode) break; }
                    catch (HttpRequestException) { }
                }
            }
            (await http.GetAsync("/__fixture/ready", ct)).EnsureSuccessStatusCode();
            await VerifyWebsiteAsync();
            await verify();
        }

        async Task<Guid> StoredReportAsync()
        {
            await using var db = new SqlConnection(sql.ConnectionString);
            await db.OpenAsync(ct);
            await using var query = new SqlCommand("""
                IF (SELECT COUNT(*) FROM sys.tables WHERE name LIKE 'SeoGeoAudit%') <> 8
                    THROW 50000, 'Expected eight audit tables', 1;
                IF (EXISTS (SELECT 1 FROM SeoGeoAuditRuns WHERE Id='12345678-0000-0000-0000-000000000001'))
                    AND NOT EXISTS (SELECT 1 FROM SeoGeoAuditRuns WHERE Id='12345678-0000-0000-0000-000000000001'
                    AND HealthScore=100 AND ErrorMessage='before upgrade') THROW 50001, 'Legacy report lost', 1;
                IF (SELECT COUNT(*) FROM umbracoDocument WHERE published=1) <> 3
                    OR NOT EXISTS (SELECT 1 FROM umbracoMediaVersion) THROW 50002, 'Incomplete website', 1;
                SELECT TOP 1 r.Id FROM SeoGeoAuditRuns r
                JOIN SeoGeoAuditRunCheckResults c ON c.AuditRunId=r.Id
                JOIN SeoGeoAuditResultScopes s ON s.ResultId=c.Id AND s.RunId=r.Id
                WHERE r.TotalChecks=6 AND r.PassedChecks=6 AND c.CheckId='onpage.title.exists'
                GROUP BY r.Id HAVING COUNT(*)=6 AND COUNT(DISTINCT s.SiteId)=2
                    AND COUNT(DISTINCT s.Culture)=2 AND COUNT(DISTINCT c.DocumentId)=3 ORDER BY MAX(r.StartedAtUtc) DESC;
                """, db);
            return Assert.IsType<Guid>(await query.ExecuteScalarAsync(ct));
        }

        await RunAsync(Command("bash", "tests/UmbracoHost/prepare-ui.sh"));
        Guid report = default;
        await WithSiteAsync(restart: false, async () =>
        {
            await RunAsync(Command("node", "node_modules/@playwright/test/cli.js", "test",
                "-c", "tests/E2E/real/playwright.config.ts", "--output", Path.Combine(home.FullName, "results")));
            report = await StoredReportAsync();
        });
        await using var connection = new SqlConnection(sql.ConnectionString);
        await connection.OpenAsync(ct);
        await using var snapshots = new SqlCommand("""
            SELECT COUNT(*) FROM SeoGeoAuditSnapshots
            WHERE RunId=@report AND ScoreVersion=3 AND Culture IN ('en-US','fr-FR') AND HealthScore=100
              AND ISJSON(CategoryScoresJson)=1 AND CriticalCount+WarningCount+InfoCount=0
            """, connection);
        snapshots.Parameters.AddWithValue("@report", report);
        Assert.Equal(4, await snapshots.ExecuteScalarAsync(ct));
        var directory = new DirectoryInfo(Path.Combine(home.FullName, "alpha"));
        Assert.True(directory.Exists);
        var file = Path.Combine(directory.FullName, "llms.txt");
        await WithSiteAsync(restart: true, async () =>
        {
            Assert.Equal(report, await StoredReportAsync());
            Assert.Equal(4, await snapshots.ExecuteScalarAsync(ct));
            Assert.False(File.Exists(Path.Combine(home.FullName, "wwwroot", "llms.txt")));
        });
        Assert.False(File.Exists(file));
    }
}
