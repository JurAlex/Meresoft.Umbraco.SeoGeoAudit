using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class AddressChecksTests
{
    private readonly ConcurrentQueue<string> requests = [];

    /// <summary>
    /// Runs a check inside an audit run, which follows redirects. An answer is HTML, a status, "→" with an address,
    /// "type:" with a media type, "none" for no answer or "nohost" for an unknown host.
    /// </summary>
    private async Task<CheckResult> RunAsync(IAuditCheck check, Func<string, string> answer, string url = PageUrl, bool external = false)
    {
        using var cache = new AuditRunCache(new HttpClient(new MockHttpHandler
        {
            Handler = request =>
            {
                requests.Enqueue($"{request.Method} {request.RequestUri}");
                var text = answer(request.RequestUri!.AbsoluteUri);
                if (text == "none") throw new HttpRequestException("No answer");
                if (text == "nohost") throw new HttpRequestException("x", new SocketException((int)SocketError.HostNotFound));
                if (int.TryParse(text, out var status)) return Response("", status: (HttpStatusCode)status);
                if (text.StartsWith("type:")) return Response("", text[5..]);
                if (!text.StartsWith('→')) return Response(text);
                var redirect = Response("", status: HttpStatusCode.MovedPermanently);
                redirect.Headers.Location = new Uri(text[1..]);
                return redirect;
            }
        }));
        using var http = cache.Client("en-US");
        await using var services = new ServiceCollection().Configure<SeoGeoAuditOptions>(o => o.Scope.CheckExternalLinks = external).BuildServiceProvider();
        return await check.ExecuteAsync(new AuditContext
        {
            Url = url, SiteDomain = new Uri(url).GetLeftPart(UriPartial.Authority), Culture = "en-US", Http = http,
            Services = services, Thresholds = new Dictionary<string, string>()
        }, default);
    }

    [Theory]
    [InlineData("404", AuditStatus.Passed)]
    [InlineData("410", AuditStatus.Passed)]
    [InlineData("<h1>Not found</h1>", AuditStatus.Failed)]
    [InlineData("→https://example.test/", AuditStatus.Failed)]
    [InlineData("500", AuditStatus.Failed)]
    [InlineData("403", AuditStatus.Skipped)]
    [InlineData("none", AuditStatus.Error)]
    public async Task AMissingPageMustAnswer404(string answer, AuditStatus expected) => Assert.Equal(expected,
        (await RunAsync(new SoftNotFoundCheck(), url => url == "https://example.test/" ? "Home" : answer)).Status);

    [Theory]
    [InlineData("https://example.test/", "https://www.example.test/", "→https://example.test/", AuditStatus.Passed)]
    [InlineData("https://www.example.test/", "https://example.test/", "→https://www.example.test/", AuditStatus.Passed)]
    [InlineData("https://example.test/", "https://www.example.test/", "Home", AuditStatus.Failed)]
    [InlineData("https://example.test/", "https://www.example.test/", "<link rel=canonical href='https://example.test/'>", AuditStatus.Passed)]
    [InlineData("https://example.test/", "https://www.example.test/", "<link rel=canonical href='/'>", AuditStatus.Failed)]
    [InlineData("https://example.test/", "https://www.example.test/", "nohost", AuditStatus.NotApplicable)]
    [InlineData("https://example.test/", "https://www.example.test/", "404", AuditStatus.NotApplicable)]
    public async Task OnlyOneHostShowsTheSite(string site, string variant, string answer, AuditStatus expected) =>
        Assert.Equal(expected, (await RunAsync(new HostVariantCheck(), url => url == variant ? answer : "Home", site)).Status);

    [Theory]
    [InlineData("http://localhost/")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("https://example.test:8443/")]
    public async Task HostsWithoutAVariantAreNotRequested(string site)
    {
        Assert.Equal(AuditStatus.NotApplicable, (await RunAsync(new HostVariantCheck(), _ => "Home", site)).Status);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("/a", "/a/", "Same", AuditStatus.Failed)]
    [InlineData("/a/", "/a", "Same", AuditStatus.Failed)]
    [InlineData("/a", "/a/", "404", AuditStatus.Passed)]
    [InlineData("/a", "/a/", "→https://example.test/a", AuditStatus.Passed)]
    [InlineData("/a", "/a/", "<link rel=canonical href='/a'>", AuditStatus.Passed)]
    [InlineData("/a.html", "/", "Same", AuditStatus.NotApplicable)]
    [InlineData("/", "/x", "Same", AuditStatus.NotApplicable)]
    public async Task OneFormOfTheSlashShowsThePage(string page, string variant, string answer, AuditStatus expected)
    {
        var result = await RunAsync(new TrailingSlashCheck(), url => url.EndsWith("/sitemap.xml") ? $"<urlset><url><loc>https://example.test{page}</loc></url></urlset>"
            : url == "https://example.test" + variant ? answer : "Page");
        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task AMissingSitemapHasItsOwnFinding() =>
        Assert.Equal(AuditStatus.NotApplicable, (await RunAsync(new TrailingSlashCheck(), _ => "404")).Status);

    [Theory]
    [InlineData("https://example.test/i.jpg", "type:image/jpeg", AuditStatus.Passed)]
    [InlineData("https://example.test/i.jpg", "type:image/svg+xml", AuditStatus.Failed)]
    [InlineData("https://example.test/i.jpg", "type:text/html", AuditStatus.Failed)]
    [InlineData("https://example.test/i.jpg", "404", AuditStatus.Failed)]
    [InlineData("https://example.test/i.jpg", "none", AuditStatus.Skipped)]
    [InlineData("/i.jpg", "type:image/jpeg", AuditStatus.Failed)]
    [InlineData("", "404", AuditStatus.NotApplicable)]
    [InlineData("https://cdn.test/i.jpg", "404", AuditStatus.NotApplicable)]
    [InlineData("https://cdn.test/i.jpg", "404", AuditStatus.Failed, true)]
    public async Task TheOpenGraphImageMustOpen(string image, string answer, AuditStatus expected, bool external = false)
    {
        Assert.Equal(expected, (await RunAsync(new OgImageCheck(), url => url == PageUrl ? $"<meta property=og:image content='{image}'>" : answer, external: external)).Status);
        if (!external) Assert.DoesNotContain(requests, r => r.Contains("cdn.test"));
    }

    [Fact]
    public async Task OtherSitesAreNotRequestedByDefault()
    {
        Assert.Equal(AuditStatus.NotApplicable, (await RunAsync(new LinksBrokenExternalCheck(), _ => "<a href='https://other.test/'>x</a>")).Status);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("404", AuditStatus.Failed)]
    [InlineData("410", AuditStatus.Failed)]
    [InlineData("nohost", AuditStatus.Failed)]
    [InlineData("→https://gone.test/404", AuditStatus.Failed)]
    [InlineData("401", AuditStatus.Passed)]
    [InlineData("403", AuditStatus.Passed)]
    [InlineData("429", AuditStatus.Passed)]
    [InlineData("503", AuditStatus.Passed)]
    [InlineData("none", AuditStatus.Passed)]
    public async Task OnlyAClearAnswerMakesAnExternalLinkBroken(string answer, AuditStatus expected)
    {
        var result = await RunAsync(new LinksBrokenExternalCheck(), url => url == PageUrl
            ? "<a href='https://fine.test/'>x</a><a href='https://other.test/x'>x</a><a href='/own'>x</a>"
            : url.StartsWith("https://fine.test") ? "OK" : url.StartsWith("https://gone.test") ? "404" : answer, external: true);
        Assert.Equal(expected, result.Status);
        Assert.DoesNotContain(requests, r => r.EndsWith("/own"));
        if (expected == AuditStatus.Failed) Assert.Equal("https://other.test/x", Assert.Single(Violations.Read(result.DetailsJson)!.Items).Target);
    }

    /// <summary>A server without internet access finds no host at all.</summary>
    [Fact]
    public async Task ServersWithoutInternetAccessReportNothing() => Assert.Equal(AuditStatus.Skipped, (await RunAsync(new LinksBrokenExternalCheck(),
        url => url == PageUrl ? "<a href='https://a.test/'>x</a><a href='https://b.test/'>x</a>" : "nohost", external: true)).Status);
}
