using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Xunit;

namespace SeoGeoAudit.RealHost;

internal static class Preview
{
    private const string Url = "http://127.0.0.1:51874";
    internal static bool IsSelected => Environment.GetEnvironmentVariable("SEOGEO_TEST_URL") == Url;

    internal static string Connection()
    {
        Assert.True(IsSelected);
        Assert.Equal("1", Database.Require("SEOGEO_REAL_RUNNING"));
        Assert.Equal("1", Database.Require("SEOGEO_TEST_KEEP"));
        var sql = new SqlConnectionStringBuilder(Database.Require("SEOGEO_TEST_SQLSERVER"));
        Assert.True(ushort.TryParse(Database.Require("SEOGEO_PREVIEW_SQL_PORT"), out var port) && port > 0);
        Assert.Equal($"127.0.0.1,{port}", sql.DataSource);
        Assert.EndsWith("Preview", sql.InitialCatalog);
        Assert.Equal(Database.Require("SEOGEO_TEST_CATALOG"), sql.InitialCatalog);
        return sql.ConnectionString;
    }

    internal static async Task VerifyAsync(string root, CancellationToken ct)
    {
        await using var db = new SqlConnection(Connection());
        await db.OpenAsync(ct);
        // Replay the production migration batches on isolated tables in a rolled-back transaction.
        await using (var tx = (SqlTransaction)await db.BeginTransactionAsync(ct))
        {
            var prefix = "Probe" + Guid.NewGuid().ToString("N");
            async Task Execute(string statement)
            {
                var isolated = Regex.Replace(statement, @"\bSeoGeoAudit", prefix);
                await using var cmd = new SqlCommand(isolated, db, tx);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            foreach (var migration in new[] { "InitialCreate", "ResultScopes", "ScoreMetrics", "AuditLifecycle",
                         "AuditProgressColumns", "SourceRoots", "SiteAuditReports", "ResultProfiles", "ResultTemplates", "IgnoreRules" })
            {
                var source = await File.ReadAllTextAsync(Path.Combine(root, "src/Meresoft.Umbraco.SeoGeoAudit/Data/Migrations",
                    migration + ".cs"), ct);
                var batches = Regex.Matches(source, @"Execute\.Sql\((.*?)\)\.Do\(\);", RegexOptions.Singleline);
                Assert.NotEmpty(batches);
                foreach (Match batch in batches) await Execute(batch.Groups[1].Value.Trim('"'));
                if (migration == "InitialCreate")
                    await Execute("""
                        INSERT INTO SeoGeoAuditRuns (Id,StartedAtUtc,Status,[Trigger],TotalChecks,PassedChecks,FailedChecks,HealthScore,ErrorMessage)
                        VALUES (NEWID(),SYSUTCDATETIME(),1,0,1,1,0,100,'before upgrade')
                        """);
            }
            await Execute("""
                IF NOT EXISTS (SELECT 1 FROM SeoGeoAuditRuns WHERE HealthScore=100 AND ErrorMessage='before upgrade'
                    AND LastActivityUtc IS NULL AND ScoreMetricsJson IS NULL AND IsSiteAudit IS NULL AND ProcessedPages IS NULL)
                    THROW 50000, 'Upgrade lost legacy data', 1;
                SELECT EditorField, SourceRootId FROM SeoGeoAuditResultScopes;
                SELECT ScoreVersion FROM SeoGeoAuditSnapshots;
                """);
            await tx.RollbackAsync(ct);
        }

        using var http = new HttpClient { BaseAddress = new Uri(Url) };
        async Task<string> Report()
        {
            Assert.Contains("<h1", await http.GetStringAsync("/",ct));
            await using var cmd = new SqlCommand("""
                IF (SELECT COUNT(*) FROM sys.tables WHERE name LIKE 'SeoGeoAudit%') <> 8
                    THROW 50000, 'Unexpected schema', 1;
                IF EXISTS (SELECT 1 FROM SeoGeoAuditRuns WHERE Status=0)
                    THROW 50001, 'An audit is active', 1;
                SELECT TOP 1 CONCAT(r.Id,':',r.HealthScore,':',r.TotalChecks,':',r.FailedChecks)
                FROM SeoGeoAuditRuns r
                WHERE IsSiteAudit=1 AND Status=1 AND ISJSON(ScoreMetricsJson)=1
                AND (SELECT COUNT(*) FROM SeoGeoAuditRunCheckResults c WHERE c.AuditRunId=r.Id AND c.Status<>4)=r.TotalChecks
                AND EXISTS (SELECT 1 FROM SeoGeoAuditResultScopes s WHERE s.RunId=r.Id AND s.EditorField IS NOT NULL)
                AND EXISTS (SELECT 1 FROM SeoGeoAuditSnapshots s WHERE s.RunId=r.Id AND s.ScoreVersion IN (2,3,4) AND ISJSON(s.CategoryScoresJson)=1)
                ORDER BY FinishedAtUtc DESC
                """,db);
            return Assert.IsType<string>(await cmd.ExecuteScalarAsync(ct));
        }
        var original = await Report();
        var job = Database.Require("SEOGEO_TEST_LAUNCH_AGENT");
        Assert.Matches(@"^gui/\d+/local\.meresoft\.[a-z0-9-]+$",job);
        using var restart = Process.Start(new ProcessStartInfo("launchctl") {
            UseShellExecute=false, ArgumentList={"kickstart","-k",job}
        })!;
        await restart.WaitForExitAsync(ct);
        Assert.Equal(0,restart.ExitCode);
        for (var i=0;i<60;i++)
        {
            await Task.Delay(1000,ct);
            try
            {
                using var ready = await http.GetAsync("/umbraco/",ct);
                if (ready.IsSuccessStatusCode) break;
            }
            catch (HttpRequestException) { }
        }
        Assert.Equal(original,await Report());
    }
}
