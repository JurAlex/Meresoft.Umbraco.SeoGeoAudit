using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Failures keep their stack in the server log and stay anonymous in the API and the database.</summary>
public sealed class ErrorLoggingTests
{
    private const string Detail = "private-detail";

    private static async Task<string> EntryAsync(TestHost host, params string[] parts)
    {
        for (var i = 0; i < 200; i++)
        {
            if (host.Messages.FirstOrDefault(m => parts.All(m.Contains)) is { } entry) return entry;
            await Task.Delay(25);
        }
        throw new Xunit.Sdk.XunitException($"No log entry contains: {string.Join(", ", parts)}");
    }

    [Fact]
    public async Task FailedRunIsTraceableByIdButAnonymousInTheApi()
    {
        await using var host = new TestHost { OnCrawl = () => throw new InvalidOperationException(Detail) };
        using var client = host.CreateClient();
        var response = await client.PostAsJsonAsync(TestHost.Api + "/runs", new { full = true });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var id = JsonDocument.Parse(body).RootElement.EnumerateObject().First().Value.GetGuid();

        Assert.Contains("   at ", await EntryAsync(host, $"Audit {id} failed", Detail));
        Assert.Contains("   at ", await EntryAsync(host, "Background", id.ToString(), Detail));
        body = await client.GetStringAsync($"{TestHost.Api}/runs/{id}");
        Assert.Contains(nameof(InvalidOperationException), body);
        Assert.DoesNotContain(Detail, body);
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRuns.SingleAsync();
        Assert.Equal(nameof(InvalidOperationException), run.ErrorMessage);
    }

    [Fact]
    public async Task RunThatCannotStartReturnsAnonymousProblem()
    {
        var service = Substitute.For<ISeoGeoAuditService>();
        service.RunAsync(default!, default).ReturnsForAnyArgs<AuditRun>(_ => throw new InvalidOperationException(Detail));
        await using var host = new TestHost { ServicesSetup = s => s.AddSingleton(service) };
        using var client = host.CreateClient();
        var response = await client.PostAsJsonAsync(TestHost.Api + "/runs", new { full = true });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain(Detail, await response.Content.ReadAsStringAsync());
        Assert.Contains("   at ", await EntryAsync(host, "Background", Detail));
    }

    [Fact]
    public async Task FailedPageAuditIsTraceableById()
    {
        var results = Substitute.For<ICheckResultRepository>();
        results.BulkInsertAsync(default!, default).ReturnsForAnyArgs(_ => throw new InvalidOperationException(Detail));
        await using var host = new TestHost { ServicesSetup = s => s.AddSingleton(results) };
        using var client = host.CreateClient();
        await client.PostAsync(TestHost.Api + "/page/1", null);
        await using var scope = host.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRuns.SingleAsync();
        Assert.Equal(nameof(InvalidOperationException), run.ErrorMessage);
        Assert.Contains("   at ", await EntryAsync(host, run.Id.ToString(), Detail));
    }

    [Fact]
    public async Task ScheduledFailureKeepsItsStack()
    {
        var service = Substitute.For<ISeoGeoAuditService>();
        service.RunAsync(default!, default).ReturnsForAnyArgs<AuditRun>(_ => throw new InvalidOperationException(Detail));
        await using var host = new TestHost
        {
            OptionsSetup = o => o.Schedule.Cron = "* * * * *", ServicesSetup = s => s.AddSingleton(service)
        };
        using var client = host.CreateClient();
        var clock = new StepClock(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var scheduler = ActivatorUtilities.CreateInstance<AuditScheduler>(host.Services, clock);
        await scheduler.StartAsync(default);
        await clock.StepAsync();
        Assert.Contains("   at ", await EntryAsync(host, "Scheduled", Detail));
        await scheduler.StopAsync(default);
    }

    [Fact]
    public async Task MaintenanceFailureKeepsItsStack()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        var scopes = Substitute.For<IServiceScopeFactory>();
        scopes.CreateScope().Returns(_ => throw new InvalidOperationException(Detail));
        using var maintenance = new AuditMaintenance(scopes, new RunActivity(), TimeProvider.System,
            host.Services.GetRequiredService<ILogger<AuditMaintenance>>());
        await maintenance.StartAsync(default);
        Assert.Contains("   at ", await EntryAsync(host, "maintenance", Detail));
        await maintenance.StopAsync(default);
    }
}
