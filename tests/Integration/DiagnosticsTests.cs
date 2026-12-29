using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Diagnostics;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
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

    [Fact]
    public async Task ThirdPartyCheckKeepsRegistryConsistent()
    {
        var custom = Substitute.For<IAuditCheck>();
        custom.Id.Returns("acme.custom");
        await using var host = new TestHost
        {
            OptionsSetup = o => o.Schedule.Enabled = false, ServicesSetup = s => s.AddSingleton(custom)
        };
        using var client = host.CreateClient();
        Assert.Same(custom, host.Services.GetRequiredService<IAuditCheckRegistry>().GetById("acme.custom"));
        var report = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Consistent", report.GetProperty("checks").GetProperty("registries").GetString());
        Assert.Equal("Healthy", report.GetProperty("status").GetString());
    }

    [Fact]
    public async Task EmptyRegistryIsReported()
    {
        await using var host = new TestHost { ServicesSetup = s =>
        {
            foreach (var check in s.Where(d => d.ServiceType == typeof(IAuditCheck)).ToArray()) s.Remove(check);
        }};
        using var client = host.CreateClient();
        var report = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Inconsistent", report.GetProperty("checks").GetProperty("registries").GetString());
        Assert.Equal("Unhealthy", report.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void HostHealthRegistrationIsTaggedAndOptional(string? enabled, bool registered)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Meresoft:SeoGeoAudit:HealthCheck:Enabled"] = enabled }).Build();
        var services = new ServiceCollection().AddOptions();
        AuditHealthCheck.Register(services, config);
        using var provider = services.BuildServiceProvider();
        var entries = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        Assert.Contains(services, d => d.ServiceType == typeof(AuditHealthCheck));
        if (!registered) Assert.Empty(entries);
        else
        {
            var entry = Assert.Single(entries);
            Assert.Equal("Meresoft.SeoGeoAudit", entry.Name);
            Assert.Equal(["seogeoaudit"], entry.Tags);
        }
    }
}

/// <summary>Startup with settings that another Data Protection key ring encrypted.</summary>
public sealed class UnreadableSettingsTests
{
    private const string Health = TestHost.Api + "/health";

    [Fact]
    public async Task PausesScheduleKeepsStoredDataAndRecoversAfterSave()
    {
        var service = Substitute.For<ISeoGeoAuditService>();
        await using var host = new TestHost
        {
            OptionsSetup = o => o.Schedule.Cron = "* * * * *",
            ServicesSetup = s =>
            {
                s.AddSingleton(service);
                s.AddSingleton<FieldOverrides>();
                s.AddSingleton<IPostConfigureOptions<SeoGeoAuditOptions>>(sp => sp.GetRequiredService<SettingsOverrides>());
                s.AddSingleton<IOptions<SeoGeoAuditOptions>, CurrentAuditOptions>();
            }
        };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var foreign = new EphemeralDataProtectionProvider().CreateProtector("SeoGeoAudit.RuntimeOptions").Protect("{}");
        var row = new AuditSetting { Id = Guid.NewGuid(), Key = "SeoGeoAudit.RuntimeOptions", ValueJson = JsonSerializer.Serialize(foreign) };
        db.Add(row);
        db.Add(new AuditSetting { Id = Guid.NewGuid(), Key = "AutoFix.Fields.landing", Culture = "en-US", ValueJson = """{"Title":["seoTitle"]}""" });
        await db.SaveChangesAsync();

        var runtime = Substitute.For<IRuntimeState>();
        runtime.Level.Returns(RuntimeLevel.Run);
        await ActivatorUtilities.CreateInstance<SettingsStartup>(host.Services, runtime)
            .HandleAsync(new UmbracoApplicationStartedNotification(false), default);

        var clock = new StepClock(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var scheduler = ActivatorUtilities.CreateInstance<AuditScheduler>(host.Services, clock);
        await scheduler.StartAsync(default);
        for (var i = 0; i < 5; i++) await clock.StepAsync();
        await scheduler.StopAsync(default);
        await service.DidNotReceiveWithAnyArgs().RunAsync(default!, default);

        var report = await client.GetFromJsonAsync<JsonElement>(Health);
        Assert.Equal("Degraded", report.GetProperty("status").GetString());
        var checks = report.GetProperty("checks");
        Assert.Equal("Unreadable", checks.GetProperty("settings").GetString());
        Assert.Contains("Data Protection", checks.GetProperty("settingsReason").GetString());
        Assert.Equal("Disabled", checks.GetProperty("scheduler").GetString());
        Assert.Contains(host.Messages, m => m.Contains("could not be decrypted") && m.Contains(nameof(CryptographicException)));
        Assert.Equal(["seoTitle"], host.Services.GetRequiredService<FieldOverrides>().Value.Types["landing"]["en-US"].Title!);
        await db.Entry(row).ReloadAsync();
        Assert.Equal(JsonSerializer.Serialize(foreign), row.ValueJson);

        var saved = new SeoGeoAuditOptions();
        saved.Schedule.Enabled = true;
        // The unreadable row can hold provider credentials, so replacing it takes the Integrations permission too.
        client.DefaultRequestHeaders.Authorization = new("Bearer", "settings");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(TestHost.Api + "/settings", saved)).StatusCode);
        await db.Entry(row).ReloadAsync();
        Assert.Equal(JsonSerializer.Serialize(foreign), row.ValueJson);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "integration");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(TestHost.Api + "/settings", saved)).StatusCode);
        checks = (await client.GetFromJsonAsync<JsonElement>(Health)).GetProperty("checks");
        Assert.Equal("Valid", checks.GetProperty("settings").GetString());
        Assert.False(checks.TryGetProperty("settingsReason", out _));
        Assert.True(host.Services.GetRequiredService<IOptionsMonitor<SeoGeoAuditOptions>>().CurrentValue.Schedule.Enabled);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "settings");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(TestHost.Api + "/settings", saved)).StatusCode);
    }
}
