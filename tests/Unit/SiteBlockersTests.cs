using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>Decides from responses the audit has already read whether a whole site is closed to search.</summary>
public sealed class SiteBlockersTests
{
    [Theory]
    [InlineData("User-agent: *\nDisallow: /", true)]
    [InlineData("user-agent: *\nCrawl-delay: 5\ndisallow: /* # everything", true)]
    [InlineData("User-agent: Other\nUser-agent: *\nDisallow: /", true)]
    [InlineData("User-agent: *\nDisallow: /\nAllow: /news/", false)]
    [InlineData("User-agent: *\nDisallow: /admin", false)]
    [InlineData("User-agent: *\nDisallow:", false)]
    [InlineData("User-agent: GPTBot\nDisallow: /", false)]
    [InlineData("User-agent: *\nDisallow: /\n\nUser-agent: Googlebot\nDisallow:", false)]
    [InlineData("User-agent: *\nDisallow: /\n\nUser-agent: Googlebot\nDisallow: /", true)]
    [InlineData("User-agent: *\nDisallow: /\n\nUser-agent: UptimeMonitor\nDisallow:", true)]
    [InlineData("\uFEFFUser-agent: *\r\nDisallow: /", true)]
    [InlineData("", false)]
    public void RobotsMustCloseTheRootToEveryone(string robots, bool closed) =>
        Assert.Equal(closed, SiteBlockers.ClosedToAll(robots));

    private static async Task<BlockerReason[]> AuditAsync(Func<string, HttpResponseMessage> respond, params string[] read)
    {
        using var cache = new AuditRunCache(new HttpClient(new MockHttpHandler { Handler = r => respond(r.RequestUri!.AbsolutePath) }));
        var blockers = new SiteBlockers(cache, TimeSpan.FromSeconds(5));
        foreach (var path in new[] { "/1", "/2" })
            blockers.Track(1, "https://example.test", "en-US", "https://example.test" + path);
        using var http = cache.Client("en-US");
        foreach (var path in read)
            try { using var response = await http.GetAsync("https://example.test" + path); }
            catch (HttpRequestException) { }
        return (await blockers.FinishAsync(default)).Select(b => b.Reason).ToArray();
    }

    private static HttpResponseMessage Page(string html, HttpStatusCode status = HttpStatusCode.OK) =>
        AuditContextBuilder.Response(html, "text/html", status);

    private static readonly string Noindex = "<meta name=robots content=noindex>";

    [Theory]
    [InlineData(20000, 100, true)]
    [InlineData(1, 1, false)]
    public async Task PageLimitControlsCertainty(int published, int limit, bool possible)
    {
        using var cache = new AuditRunCache(new HttpClient(new MockHttpHandler { Handler = _ => Page("") }));
        var blockers = new SiteBlockers(cache, TimeSpan.FromSeconds(5));
        foreach (var i in Enumerable.Range(1, published).Take(limit))
        {
            var url = $"https://example.test/{i}";
            blockers.Track(1, "https://example.test", "en", url);
            using var response = Page(Noindex);
            await cache.Pages.Signals.ReadAsync(new Uri(url), response, default);
        }
        var result = Assert.Single(await blockers.FinishAsync(default, published > limit));
        Assert.Equal(BlockerReason.NoindexEverywhere, result.Reason);
        Assert.Equal(possible, result.Possible);
        Assert.True(Assert.Single(await blockers.FinishAsync(default, filtered: true)).Possible);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => blockers.FinishAsync(new CancellationToken(true)));
    }

    [Fact]
    public async Task UnavailableRequiresConfirmedFailures()
    {
        using var cache = new AuditRunCache(new HttpClient(new MockHttpHandler { Handler = _ => Page("") }));
        var blockers = new SiteBlockers(cache, TimeSpan.FromSeconds(5));
        var page = new Uri("https://example.test/1");
        blockers.Track(1, "https://example.test", "en", page.AbsoluteUri);
        cache.Pages.Signals.Failed(page);
        Assert.True(Assert.Single(await blockers.FinishAsync(default)).Possible);
        using var response = Page("", HttpStatusCode.ServiceUnavailable);
        await cache.Pages.Signals.ReadAsync(page, response, default);
        Assert.False(Assert.Single(await blockers.FinishAsync(default)).Possible);
        blockers.Track(1, "https://example.test", "en", "https://example.test/2");
        Assert.True(Assert.Single(await blockers.FinishAsync(default)).Possible);
    }

    [Fact]
    public async Task EveryReadPageMustHaveNoindex()
    {
        Assert.Equal([BlockerReason.NoindexEverywhere], await AuditAsync(p => Page(p == "/robots.txt" ? "" : Noindex), "/1", "/2"));
        Assert.Empty(await AuditAsync(p => Page(p == "/1" ? Noindex : ""), "/1", "/2"));
        // A page that failed says nothing about indexing.
        Assert.Equal([BlockerReason.NoindexEverywhere], await AuditAsync(
            p => p == "/2" ? Page("", HttpStatusCode.BadGateway) : Page(p == "/1" ? Noindex : ""), "/1", "/2"));
        Assert.Empty(await AuditAsync(_ => Page("")));
    }

    [Fact]
    public async Task HeaderCountsAsNoindex() =>
        Assert.Equal([BlockerReason.NoindexEverywhere], await AuditAsync(p =>
        {
            var page = Page("");
            if (p != "/robots.txt") page.Headers.TryAddWithoutValidation("X-Robots-Tag", "noindex");
            return page;
        }, "/1", "/2"));

    [Fact]
    public async Task UnavailableSiteHasNoSuccessfulPage()
    {
        Assert.Equal([BlockerReason.Unavailable], await AuditAsync(_ => throw new HttpRequestException("down"), "/1", "/2"));
        Assert.Equal([BlockerReason.Unavailable], await AuditAsync(_ => Page("", HttpStatusCode.ServiceUnavailable), "/1"));
        var calls = 0;
        // A retry that succeeds replaces the failure.
        Assert.Empty(await AuditAsync(p => p == "/1" && calls++ == 0 ? Page("", HttpStatusCode.BadGateway) : Page(""), "/1", "/1"));
    }

    [Fact]
    public async Task UnreadableRobotsIsNotABan()
    {
        Assert.Empty(await AuditAsync(p => p == "/robots.txt" ? throw new HttpRequestException("reset") : Page(""), "/1"));
        Assert.Empty(await AuditAsync(p => p == "/robots.txt"
            ? Page("User-agent: *\nDisallow: /", HttpStatusCode.BadGateway) : Page(""), "/1"));
        Assert.Equal([BlockerReason.RobotsDisallowAll], await AuditAsync(
            p => Page(p == "/robots.txt" ? "User-agent: *\nDisallow: /" : ""), "/1"));
    }

    [Fact]
    public async Task RobotsClosesASiteOnlyOnEveryDomain()
    {
        using var cache = new AuditRunCache(new HttpClient(new MockHttpHandler
        {
            Handler = r => Page(r.RequestUri!.AbsolutePath == "/robots.txt" && r.RequestUri.Host != "open.test"
                ? "User-agent: *\nDisallow: /" : "")
        }));
        var blockers = new SiteBlockers(cache, TimeSpan.FromSeconds(5));
        blockers.Track(1, "https://closed.test", "en-US", "https://closed.test/");
        blockers.Track(1, "https://open.test", "en-US", "https://open.test/");
        blockers.Track(2, "https://closed.test", "en-US", "https://closed.test/two");
        Assert.Equal(2, blockers.Sites);
        Assert.Equal(new ScoreBlocker(2, BlockerReason.RobotsDisallowAll), Assert.Single(await blockers.FinishAsync(default)));
    }
}
