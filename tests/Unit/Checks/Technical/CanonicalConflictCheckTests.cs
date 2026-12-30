using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class CanonicalConflictCheckTests() : AuditCheckTestBase(new CanonicalConflictCheck())
{
    [Theory]
    [InlineData("", AuditStatus.Passed)]
    [InlineData("<link rel=canonical href=''>", AuditStatus.Passed)]
    [InlineData("<link rel=canonical href='/page'>", AuditStatus.Passed)]
    [InlineData("<link rel=canonical href='/page?other'>", AuditStatus.Failed)]
    [InlineData("<link rel=canonical href='/page'><link rel=canonical href='/page'>", AuditStatus.Failed)]
    public async Task CompareResolvedAddresses(string links, AuditStatus expected)
    {
        var ctx = WithHtml(links + $"<meta property='og:url' content='{PageUrl}'>");
        Assert.Equal(expected, (await new CanonicalConflictCheck().ExecuteAsync(ctx, default)).Status);
    }

    protected override AuditContext Passing() => WithHtml("<link rel=canonical href='/page'><meta property='og:url' content='/page'>");

    protected override AuditContext Failing() => WithHtml("<link rel=canonical href='/page'><meta property='og:url' content='/other'>");
}
