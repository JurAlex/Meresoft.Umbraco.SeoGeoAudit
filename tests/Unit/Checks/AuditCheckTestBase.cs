using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks;

public abstract class AuditCheckTestBase(IAuditCheck check)
{
    protected abstract AuditContext Passing();
    protected abstract AuditContext Failing();
    protected virtual AuditContext Error() => AuditContextBuilder.NetworkError();

    [Fact]
    public async Task Execute_Pass_Returns_Passed() => await VerifyAsync(Passing(), AuditStatus.Passed);

    [Fact]
    public async Task Execute_Fail_Returns_Failed() => await VerifyAsync(Failing(), AuditStatus.Failed);

    [Fact]
    public async Task Execute_Error_Returns_Error() => await VerifyAsync(Error(), AuditStatus.Error);

    private async Task VerifyAsync(AuditContext context, AuditStatus expected)
    {
        using var http = context.Http;
        await using var services = context.Services as IAsyncDisposable;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await check.ExecuteAsync(context, timeout.Token);
        result.Status.Should().Be(expected, "{0} returned {1}", check.Id, result.Message);
        if (expected != AuditStatus.Passed)
            result.Message.Should().NotBeNullOrWhiteSpace();
    }
}
