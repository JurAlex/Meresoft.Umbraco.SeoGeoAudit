using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Diagnostics;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class DiagnosticsTests
{
    private const string Health = TestHost.Api + "/health";

    [Fact]
    public async Task DisabledScheduleAndEmptyHistoryAreHealthyAndReadOnly()
    {
        await using var host = new TestHost { OptionsSetup = o => o.Schedule.Enabled = false };
        using var client = host.CreateClient();
        var report = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Healthy", report.GetProperty("status").GetString());
        var checks = report.GetProperty("checks");
        Assert.Equal("Disabled", checks.GetProperty("scheduler").GetString());
        Assert.Equal("Never", checks.GetProperty("lastSuccessUtc").GetString());
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        Assert.False(await db.AuditRuns.AnyAsync());
        Assert.Empty(host.PsiCalls);
        var run = new AuditRun { Id = Guid.NewGuid(), StartedAtUtc = DateTime.UtcNow.AddHours(-1), Status = AuditRunStatus.Running };
        db.Add(run);
        await db.SaveChangesAsync();
        report = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Degraded", report.GetProperty("status").GetString());
        Assert.Equal(1, report.GetProperty("checks").GetProperty("overdueRuns").GetInt32());
        await db.Entry(run).ReloadAsync();
        Assert.Equal(AuditRunStatus.Running, run.Status);
        run.FinishedAtUtc = DateTime.UtcNow;
        run.Status = AuditRunStatus.Completed;
        await db.SaveChangesAsync();
        report = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Healthy", report.GetProperty("status").GetString());
        Assert.NotEqual("Never", report.GetProperty("checks").GetProperty("lastSuccessUtc").GetString());
        client.DefaultRequestHeaders.Authorization = new("Bearer", "reader");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Health)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(TestHost.Api + "/dashboard?siteId=3&categories=Content")).StatusCode);
    }

    [Fact]
    public async Task DatabaseFailureIsSanitizedAndNextScopeCanRecover()
    {
        await using var host = new TestHost { OptionsSetup = o => o.Schedule.Enabled = false };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var check = scope.ServiceProvider.GetRequiredService<AuditHealthCheck>();
        await scope.ServiceProvider.GetRequiredService<AuditDbContext>().DisposeAsync();
        var failed = await check.CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Unhealthy, failed.Status);
        Assert.Equal("Unavailable", failed.Data["database"]);
        Assert.Null(failed.Exception);
        var recovered = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Healthy", recovered.GetProperty("status").GetString());
    }

    [Fact]
    public async Task InvalidSettingsAndMissingSchedulerAreReported()
    {
        await using var invalid = new TestHost { TimeoutMinutes = 0 };
        using var client = invalid.CreateClient();
        var report = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Unhealthy",report.GetProperty("status").GetString());
        Assert.Equal("Invalid",report.GetProperty("checks").GetProperty("settings").GetString());
        await using var host = new TestHost();
        using var other = host.CreateClient();
        var stopped = await other.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Stopped", stopped.GetProperty("checks").GetProperty("scheduler").GetString());
        Assert.Equal("Degraded", stopped.GetProperty("status").GetString());
    }
}
