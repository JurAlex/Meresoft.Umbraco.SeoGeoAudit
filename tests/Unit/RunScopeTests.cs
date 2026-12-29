using System.Collections.Frozen;
using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class RunScopeTests
{
    [Theory]
    [InlineData("https://example.test/page", HttpStatusCode.OK, true)]
    [InlineData("https://example.test/page#top", HttpStatusCode.OK, true)]
    // The page itself decides when only the trailing slash differs.
    [InlineData("https://example.test/page/", HttpStatusCode.NotFound, true)]
    [InlineData("https://example.test/page/", HttpStatusCode.OK, false)]
    [InlineData("https://example.test/page?id=1", HttpStatusCode.NotFound, false)]
    [InlineData("https://example.test/other", HttpStatusCode.NotFound, false)]
    public async Task KnowsWhichFailuresPagesReport(string address, HttpStatusCode page, bool expected) =>
        Assert.Equal(expected, await AskAsync(address, page));

    [Fact]
    public async Task ExcludedOrUnselectedCheckReportsNothing()
    {
        Assert.False(await AskAsync(AuditContextBuilder.PageUrl, HttpStatusCode.NotFound, excluded: true));
        Assert.False(await AskAsync(AuditContextBuilder.PageUrl, HttpStatusCode.NotFound, selected: false));
    }

    private static async Task<bool> AskAsync(string address, HttpStatusCode status, bool excluded = false, bool selected = true)
    {
        using var cache = new AuditRunCache(new HttpClient(new MockHttpHandler { Handler = _ => AuditContextBuilder.Response("", status: status) }));
        string[] exclude = excluded ? [RunScope.PageStatus] : [];
        var visits = 0;
        cache.Scope = new RunScope(_ => selected, _ => new DocumentProfile("default", exclude.ToFrozenSet(), new Dictionary<string, int>()), (add, _) =>
        {
            visits++;
            add(null, AuditContextBuilder.PageUrl);
            return Task.CompletedTask;
        });
        var ctx = new AuditContext
        {
            Url = AuditContextBuilder.PageUrl, SiteDomain = "https://example.test", Culture = "en-US", Http = cache.Client("en-US"),
            Services = AuditContextBuilder.Empty().Services, Thresholds = new Dictionary<string, string>()
        };
        var answer = await RunScope.ReportsFailureAsync(ctx, new Uri(address), default);
        Assert.Equal(answer, await RunScope.ReportsFailureAsync(ctx, new Uri(address), default));
        Assert.Equal(selected ? 1 : 0, visits);
        Assert.Equal(selected && !excluded, RunScope.Reports(ctx, RunScope.PageStatus));
        return answer;
    }
}
