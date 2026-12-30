using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class ExecutionScopeTests
{
    [Fact]
    public async Task OverlappingScopesIsolateScoresAndCancellationAndExposeNoFixHandler()
    {
        await using var host = new TestHost();
        await using var first = host.Services.CreateAsyncScope();
        await using var second = host.Services.CreateAsyncScope();
        var a = first.ServiceProvider.GetRequiredService<AuditExecutionState>();
        var b = second.ServiceProvider.GetRequiredService<AuditExecutionState>();
        using var one = new AuditProgress(1, default);
        using var two = new AuditProgress(2, default);
        a.Progress = one;
        b.Progress = two;
        a.SiteScores[(1, "en")] = new AuditScoring(first.ServiceProvider.GetRequiredService<AuditCheckRegistry>());
        await one.Stop.CancelAsync();
        Assert.Same(a, first.ServiceProvider.GetRequiredService<AuditExecutionState>());
        Assert.True(a.Progress.Stop.IsCancellationRequested);
        Assert.False(b.Progress.Stop.IsCancellationRequested);
        Assert.Empty(b.SiteScores);
        Assert.Empty(second.ServiceProvider.GetServices<IAutoFix>());
        var result = await second.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
            .ApplyFixAsync(Guid.NewGuid(), 2);
        Assert.False(result.Success);
        Assert.Equal("not_supported", result.ErrorCode);
    }
}
