using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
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

    [Fact]
    public async Task CheckFailureIsLoggedOncePerRunAndCheck()
    {
        await using var host = new TestHost { ServicesSetup = services =>
        {
            // One built-in style check and one that implements the interface directly, both failing on every page.
            foreach (var type in new[] { typeof(ThinCheck), typeof(AuthorPresentCheck) })
                services.Remove(services.Single(d => d.ImplementationType == type));
            services.AddTransient<IAuditCheck>(_ => new Broken("content.thin"));
            var direct = Substitute.For<IAuditCheck>();
            direct.Id.Returns("content.author.present");
            direct.ExecuteAsync(default!, default).ReturnsForAnyArgs<CheckResult>(_ => throw new FormatException(Detail));
            services.AddSingleton(direct);
        }};
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var options = new AuditOptions { Full = true, OnlyChecks = ["content.thin", "content.author.present"] };
        var runs = new[] { await service.RunAsync(options), await service.RunAsync(options) };
        var page = await service.AuditPageAsync(1, "en-US");

        var rows = await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditRunCheckResults.ToListAsync();
        foreach (var id in runs.Select(r => r.Id).Append(page.Results[0].AuditRunId))
            foreach (var (check, error) in new[] { ("content.thin", nameof(NullReferenceException)), ("content.author.present", nameof(FormatException)) })
            {
                var failed = rows.Where(r => r.AuditRunId == id && r.CheckId == check).ToArray();
                Assert.Equal(id == page.Results[0].AuditRunId ? 1 : 3, failed.Length);
                Assert.All(failed, r => Assert.Equal((AuditStatus.Error, error), (r.Status, r.Message)));
                var entry = Assert.Single(host.Messages, m => m.Contains(id.ToString()) && m.Contains(check));
                Assert.Contains(error, entry);
                Assert.Contains(Detail, entry);
                Assert.Contains("   at ", entry);
            }
    }

    private sealed class Broken(string id) : AuditCheckBase
    {
        public override string Id => id;
        public override string Title => id;
        public override AuditCategory Category => AuditCategory.Content;
        public override AuditSeverity Severity => AuditSeverity.Warning;
        public override AuditApplicability AppliesTo => AuditApplicability.Both;
        public override string Description => id;
        public override string Recommendation => id;
        public override bool AutoFixable => false;
        protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) =>
            throw new NullReferenceException(Detail);
    }
}
