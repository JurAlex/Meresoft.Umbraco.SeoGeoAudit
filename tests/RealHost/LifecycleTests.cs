using System.Diagnostics;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace SeoGeoAudit.RealHost;

[Collection("Live database")]
public sealed class LifecycleTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2024, 3, 31, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static string Connection()
    {
        Assert.Equal("1", Database.Require("SEOGEO_REAL_RUNNING"));
        if (Preview.IsSelected) return Preview.Connection();
        Assert.Equal("http://127.0.0.1:51873", Database.Require("SEOGEO_TEST_URL"));
        var catalog = Database.Require("SEOGEO_TEST_CATALOG");
        Assert.Matches("^SeoGeoTest_[0-9a-f]{32}$", catalog);
        return new SqlConnectionStringBuilder(Database.Require("SEOGEO_TEST_SQLSERVER"))
            { InitialCatalog = catalog }.ConnectionString;
    }

    [Fact]
    public async Task LeaseAcrossProcesses()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var ct = limit.Token;
        var clock = new Clock();
        var tick = clock.Now.UtcDateTime;
        var child = Environment.GetEnvironmentVariable("SEOGEO_LEASE_PROBE");
        var name = child ?? "probe-" + Guid.NewGuid().ToString("N");
        Assert.Matches("^probe-[0-9a-f]{32}$", name);
        var store = new LeaseStore(Connection(), clock, name);
        var owner = Guid.NewGuid();
        if (child != null)
        {
            clock.Now = clock.Now.AddMinutes(2);
            Assert.False(await store.AcquireAsync(owner, tick.AddMinutes(2), ct));
            clock.Now = clock.Now.AddMinutes(1);
            Assert.False(await store.AcquireAsync(owner, tick, ct));
            Assert.True(await store.AcquireAsync(owner, tick.AddMinutes(3), ct));
            return;
        }

        await using var db = new SqlConnection(Connection());
        await db.OpenAsync(ct);
        async Task Execute(string sql)
        {
            await using var command = new SqlCommand(sql, db);
            command.Parameters.AddWithValue("@name", name);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
        }
        await Execute("INSERT INTO SeoGeoAuditLeases(Name,ExpiresUtc) VALUES(@name,'19000101')");
        try
        {
            Assert.True(await store.AcquireAsync(owner, tick, ct));
            clock.Now = clock.Now.AddMinutes(1);
            Assert.True(await store.RenewAsync(owner, ct));
            var info = new ProcessStartInfo("dotnet") { UseShellExecute = false };
            info.ArgumentList.Add("vstest");
            info.ArgumentList.Add(typeof(LifecycleTests).Assembly.Location);
            info.ArgumentList.Add("--Tests:SeoGeoAudit.RealHost.LifecycleTests.LeaseAcrossProcesses");
            info.Environment["SEOGEO_LEASE_PROBE"] = name;
            using var process = Process.Start(info)!;
            try { await process.WaitForExitAsync(ct); }
            finally { if (!process.HasExited) process.Kill(true); }
            Assert.Equal(0, process.ExitCode);
            Assert.False(await store.RenewAsync(owner, ct));
            Assert.False(await store.ReleaseAsync(owner, ct));
            clock.Now = clock.Now.AddMinutes(4);
            Assert.False(await store.AcquireAsync(owner, tick.AddMinutes(3), ct));
            Assert.True(await store.AcquireAsync(owner, tick.AddMinutes(5), ct));
            Assert.True(await store.ReleaseAsync(owner, ct));
            Assert.False(await store.AcquireAsync(Guid.NewGuid(), tick.AddMinutes(5), ct));
        }
        finally { await Execute("DELETE FROM SeoGeoAuditLeases WHERE Name=@name"); }
    }

    [Fact]
    public async Task CleanupAndRecoveryAreBoundedAndIdempotent()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var ct = limit.Token;
        var clock = new Clock();
        var now = clock.Now.UtcDateTime;
        var cutoff = now.AddMonths(-1);
        Assert.Equal(29, cutoff.Day);
        await using var db = new AuditDbContext(new DbContextOptionsBuilder<AuditDbContext>()
            .UseSqlServer(Connection()).Options);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var settings = new SeoGeoAuditOptions();
        settings.Storage.RetentionMonths = 1;
        settings.Storage.FixRollbackDays = 60;
        var retention = new AuditRetentionService(db, Options.Create(settings), clock);
        var recovery = new AuditRecoveryService(db, clock);
        Guid Run(DateTime finished, DateTime? activity = null)
        {
            var run = new AuditRun { Id = Guid.NewGuid(), StartedAtUtc = cutoff.AddDays(-40),
                Status = activity == null ? AuditRunStatus.Completed : AuditRunStatus.Running,
                FinishedAtUtc = activity == null ? finished : null };
            db.Add(run).Property<DateTime?>("LastActivityUtc").CurrentValue = activity;
            return run.Id;
        }
        Guid Row(Guid run)
        {
            var row = new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = run, CheckId = "schema.product" };
            db.Add(row);
            return row.Id;
        }
        Guid Fix(Guid row, DateTime applied)
        {
            var log = new AuditFixLog { Id = Guid.NewGuid(), CheckResultId = row, CheckId = "schema.product",
                Culture = "en-US", AppliedAtUtc = applied, BeforeJson = "{}", AfterJson = "{}" };
            db.Add(log);
            return log.Id;
        }
        var active = Run(now, now.AddMinutes(-4));
        var stale = Run(now, now.AddMinutes(-5));
        var boundary = Run(cutoff);
        var expired = Run(cutoff.AddTicks(-1));
        var reversible = Run(cutoff.AddDays(-35));
        var keep = Fix(Row(reversible), now.AddDays(-60).AddTicks(1));
        var remove = Fix(Row(expired), now.AddDays(-60));
        var activeResult = Row(active);
        for (int i = 0; i < 501; i++) Row(expired);
        var snapshot = new AuditSnapshot { Id = Guid.NewGuid(), CategoryScoresJson = "{}", CapturedAtUtc = cutoff.AddTicks(-1) };
        db.Add(snapshot);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        Assert.Equal(1, await recovery.RecoverAsync(ct));
        Assert.Equal(0, await recovery.RecoverAsync(ct));
        await retention.CleanAsync(ct);
        await retention.CleanAsync(ct);
        var failed = await db.AuditRuns.SingleAsync(r => r.Id == stale, ct);
        Assert.Equal(AuditRunStatus.Failed, failed.Status);
        Assert.Contains("heartbeat expired", failed.ErrorMessage);
        Assert.Equal(now, failed.FinishedAtUtc);
        Assert.True(await db.AuditRuns.AnyAsync(r => r.Id == active && r.Status == AuditRunStatus.Running, ct));
        Assert.True(await db.AuditRunCheckResults.AnyAsync(r => r.Id == activeResult, ct));
        Assert.True(await db.AuditRuns.AnyAsync(r => r.Id == boundary, ct));
        Assert.True(await db.AuditRuns.AnyAsync(r => r.Id == reversible, ct));
        Assert.True(await db.AuditFixLogs.AnyAsync(l => l.Id == keep, ct));
        Assert.False(await db.AuditFixLogs.AnyAsync(l => l.Id == remove, ct));
        Assert.False(await db.AuditRuns.AnyAsync(r => r.Id == expired, ct));
        Assert.False(await db.AuditRunCheckResults.AnyAsync(r => r.AuditRunId == expired, ct));
        Assert.False(await db.AuditSnapshots.AnyAsync(s => s.Id == snapshot.Id, ct));
        clock.Now = clock.Now.AddTicks(1);
        await retention.CleanAsync(ct);
        Assert.False(await db.AuditRuns.AnyAsync(r => r.Id == reversible || r.Id == boundary, ct));
        Assert.False(await db.AuditFixLogs.AnyAsync(l => l.Id == keep, ct));
        await transaction.RollbackAsync(ct);
    }
}
