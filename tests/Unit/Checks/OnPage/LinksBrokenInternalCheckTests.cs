using System.Collections.Concurrent;
using System.Net;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class LinksBrokenInternalCheckTests() : AuditCheckTestBase(new LinksBrokenInternalCheck())
{
    private readonly ConcurrentQueue<string> requests = [];

    protected override AuditContext Passing() => Page("<a href='/ok'>x</a>", _ => 200);

    protected override AuditContext Failing() => Page("<a href='/gone'>x</a>", _ => 404);

    private AuditContext Page(string html, Func<HttpRequestMessage, int> status, IServiceCollection? services = null) => Create(request =>
    {
        if (request.RequestUri!.AbsoluteUri == PageUrl) return Response(html);
        requests.Enqueue($"{request.Method} {request.RequestUri}");
        var code = status(request);
        if (code == 0) throw new HttpRequestException("No answer");
        return Response("", status: (HttpStatusCode)code);
    }, services);

    private static Task<CheckResult> RunAsync(AuditContext ctx) => new LinksBrokenInternalCheck().ExecuteAsync(ctx, default);

    [Fact]
    public async Task ListsEveryBrokenAddressOnce()
    {
        var result = await RunAsync(Page("<a href='/a#x'>x</a><a href='/a'>x</a><a href='/ok'>x</a><img src='/b.png'>",
            r => r.RequestUri!.AbsolutePath switch { "/a" => 404, "/b.png" => 500, _ => 200 }));
        var found = Violations.Read(result.DetailsJson)!;
        found.Items.Should().Equal(new Violations.Item("https://example.test/a", "HTTP 404"), new Violations.Item("https://example.test/b.png", "HTTP 500"));
        found.Complete.Should().BeTrue();
        requests.Should().BeEquivalentTo("HEAD https://example.test/a", "GET https://example.test/a", "HEAD https://example.test/ok",
            "HEAD https://example.test/b.png", "GET https://example.test/b.png");
    }

    [Theory]
    [InlineData(405, 200, AuditStatus.Passed)]
    [InlineData(401, 401, AuditStatus.Passed)]
    [InlineData(403, 403, AuditStatus.Passed)]
    [InlineData(404, 429, AuditStatus.Skipped)]
    [InlineData(429, 429, AuditStatus.Skipped)]
    [InlineData(0, 0, AuditStatus.Skipped)]
    [InlineData(503, 503, AuditStatus.Failed)]
    public async Task ConfirmsAnErrorWithAnOrdinaryRequest(int head, int get, AuditStatus expected)
    {
        var result = await RunAsync(Page("<a href='/a'>x</a>", r => r.Method == HttpMethod.Head ? head : get));
        result.Status.Should().Be(expected, result.Message);
        if (expected == AuditStatus.Skipped) result.Message.Should().Contain("1 of 1");
    }

    [Fact]
    public async Task IgnoresOtherHostsAndExcludedPaths()
    {
        var options = new ServiceCollection().Configure<SeoGeoAuditOptions>(o => o.Scope.ExcludePaths = ["/private"]);
        var result = await RunAsync(Page("""
            <a href="https://other.test/a">x</a><a href="//other.test/b">x</a><a href="https://example.test:8443/c">x</a>
            <a href="mailto:a@example.test">x</a><a href="javascript:void(0)">x</a><a href="#top">x</a><a href="">x</a>
            <a href="/private/x">x</a><img src="data:image/png;base64,AA=="><img src="https://other.test/i.png">
            """, _ => 404, options));
        result.Status.Should().Be(AuditStatus.Passed, result.Message);
        requests.Should().BeEmpty();
    }

    [Fact]
    public async Task ResolvesAddressesAgainstTheBaseElement()
    {
        await RunAsync(Page("<base href='/docs/'><a href='a'>x</a>", _ => 200));
        requests.Should().Equal("HEAD https://example.test/docs/a");
    }

    [Theory]
    [InlineData("https://other.test/x", AuditStatus.Passed)]
    [InlineData("/moved", AuditStatus.Failed)]
    public async Task DoesNotFollowARedirectToAnotherHost(string location, AuditStatus expected)
    {
        var result = await RunAsync(Create(request =>
        {
            requests.Enqueue(request.RequestUri!.AbsoluteUri);
            if (request.RequestUri.AbsoluteUri == PageUrl) return Response("<a href='/moved'>x</a>");
            var response = Response("", status: HttpStatusCode.Found);
            response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return response;
        }));
        result.Status.Should().Be(expected, result.Message);
        requests.Should().NotContain(url => url.Contains("other.test"));
    }

    [Theory]
    [InlineData(200, AuditStatus.Skipped)]
    [InlineData(404, AuditStatus.Failed)]
    public async Task PageLimitsCountDistinctAddressesAndPreserveFailures(int code, AuditStatus expected)
    {
        var services = new ServiceCollection().Configure<SeoGeoAuditOptions>(o =>
            o.Engine.MaxLinksPerPage = o.Engine.MaxImagesPerPage = 1);
        var result = await RunAsync(Page("<a href='/a'></a><a href='/a#x'></a><a href='/b'></a><img src='/i'><img src='/j'>",
            r => r.RequestUri!.AbsolutePath == "/a" ? code : 200, services));
        Assert.Equal(expected, result.Status);
        Assert.Contains("2 of 4", result.Message);
        if (code == 404) Assert.False(Violations.Read(result.DetailsJson)!.Complete);
        Assert.Equal(2, requests.Count(r => r.StartsWith("HEAD")));
        Assert.Contains("HEAD https://example.test/i", requests);
    }

    [Theory]
    [InlineData(0, AuditStatus.Skipped)]
    [InlineData(1, AuditStatus.Passed)]
    public async Task RedirectLimitIsNotALoop(int limit, AuditStatus expected)
    {
        var services = new ServiceCollection().Configure<SeoGeoAuditOptions>(o => o.Engine.MaxLinkRedirects = limit);
        var result = await RunAsync(Create(request =>
        {
            if (request.RequestUri!.AbsoluteUri == PageUrl) return Response("<a href='/first'>x</a>");
            if (request.RequestUri.AbsolutePath == "/last") return Response("");
            var response = Response("", status: HttpStatusCode.Found);
            response.Headers.Location = new Uri("/last", UriKind.Relative);
            return response;
        }, services));
        Assert.Equal(expected, result.Status);
    }
}
