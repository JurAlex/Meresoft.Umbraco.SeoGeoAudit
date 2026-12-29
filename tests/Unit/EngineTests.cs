using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Umbraco.Cms.Core.Web;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>Verifies check registration, execution and persistence.</summary>
public sealed class EngineTests
{
    private readonly IAuditRunRepository _runs = Substitute.For<IAuditRunRepository>();
    private readonly ICheckResultRepository _results = Substitute.For<ICheckResultRepository>();

    private readonly CapturingLogger<AuditRunner> _log = new();

    private AuditRunner Runner(params IAuditCheck[] checks)
    {
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient("SeoGeoAudit").Returns(_ => new HttpClient { BaseAddress = new Uri("https://example.org") });
        // The context only tracks the run. The substituted repositories never open a connection.
        var services = new ServiceCollection()
            .AddSingleton(_runs).AddSingleton(_results).AddSingleton(http).AddSingleton<ILogger<AuditRunner>>(_log).AddLogging()
            .AddSingleton(new AuditCheckRegistry(checks))
            .AddSingleton<IAuditCheckRegistry>(sp => sp.GetRequiredService<AuditCheckRegistry>())
            .AddDbContext<AuditDbContext>(o => o.UseSqlServer("Server=unused"))
            .AddScoped<RunState>().AddSingleton<SiteRunGate>().AddSingleton<DocumentProfiles>().AddScoped<Crawler>()
            .AddSingleton(Substitute.For<IUmbracoContextFactory>())
            .AddOptions().BuildServiceProvider();
        return ActivatorUtilities.CreateInstance<AuditRunner>(services.CreateScope().ServiceProvider);
    }

    [Fact]
    public void RegistryRejectsDuplicateIdsIgnoringCase()
    {
        var check = new Check("Title", _ => CheckResult.Pass());
        new AuditCheckRegistry([check]).GetById("title").Should().BeSameAs(check);
        Assert.Throws<InvalidOperationException>(() =>
            new AuditCheckRegistry([check, new Check("TITLE", _ => CheckResult.Pass())]));
    }

    [Fact]
    public async Task RunnerStoresSelectedResultsAndRoundsScore()
    {
        var runner = Runner(
            new Check("a", _ => CheckResult.Pass()),
            new Check("b", _ => CheckResult.Fail("Missing {0}", "title")),
            new Check("c", _ => throw new InvalidOperationException("broken: token=fixture-secret")),
            new Check("d", _ => CheckResult.Skip("excluded")));
        var run = await runner.RunAsync(new AuditOptions
        {
            OnlyChecks = ["A", "b", "c"], Trigger = AuditTrigger.Scheduled
        }, default);

        run.Status.Should().Be(AuditRunStatus.Completed);
        run.Trigger.Should().Be(AuditTrigger.Scheduled);
        run.TotalChecks.Should().Be(3);
        run.PassedChecks.Should().Be(1);
        run.FailedChecks.Should().Be(1);
        run.HealthScore.Should().Be(50m);
        await _results.Received().BulkInsertAsync(Arg.Is<IEnumerable<AuditRunCheckResult>>(items =>
            items.All(i => i.AuditRunId == run.Id && (i.Message == null || !i.Message.Contains("fixture-secret"))) &&
            items.Any(i => i.Message == "Missing title") &&
            items.Any(i => i.Status == AuditStatus.Error && i.Message == nameof(InvalidOperationException))), default);
    }

    [Fact]
    public async Task CheckCancellationBecomesTimeout()
    {
        var runner = Runner(new Check("slow", _ => throw new OperationCanceledException()));
        await runner.RunAsync(new AuditOptions(), default);
        await _results.Received().BulkInsertAsync(Arg.Is<IEnumerable<AuditRunCheckResult>>(items =>
            items.Single().Message == "timeout"), default);
    }

    [Fact]
    public async Task CallerCancellationPersistsFailureAndPropagates()
    {
        using var source = new CancellationTokenSource();
        var runner = Runner(new Check("cancel", _ =>
        {
            source.Cancel();
            throw new OperationCanceledException(source.Token);
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(new AuditOptions(), source.Token));
        await _runs.Received().UpdateAsync(Arg.Is<AuditRun>(r => r.Status == AuditRunStatus.Failed), CancellationToken.None);
    }

    [Fact]
    public async Task FailedRunLogsTheExceptionAndKeepsOnlyItsTypeInTheReport()
    {
        _results.BulkInsertAsync(default!, default).ReturnsForAnyArgs(_ => throw new InvalidOperationException("private-detail"));
        _runs.UpdateAsync(default!, default).ReturnsForAnyArgs(_ => throw new TimeoutException("database-detail"));
        AuditRun? run = null;
        await _runs.CreateAsync(Arg.Do<AuditRun>(r => run = r), Arg.Any<CancellationToken>());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Runner(new Check("a", _ => CheckResult.Pass())).RunAsync(new AuditOptions(), default));

        run!.ErrorMessage.Should().Be(nameof(InvalidOperationException));
        foreach (var detail in new[] { "private-detail", "database-detail" })
            _log.Entries.Should().ContainSingle(e => e.Contains(detail))
                .Which.Should().Contain(run.Id.ToString()).And.Contain("   at ");
    }

    private sealed class Check(string id, Func<AuditContext, CheckResult> execute) : AuditCheckBase
    {
        public override string Id => id;
        public override string Title => id;
        public override AuditCategory Category => AuditCategory.Content;
        public override AuditSeverity Severity => AuditSeverity.Warning;
        public override AuditApplicability AppliesTo => AuditApplicability.Both;
        public override string Description => id;
        public override string Recommendation => id;

        protected override Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct) =>
            Task.FromResult(execute(ctx));
    }
}
