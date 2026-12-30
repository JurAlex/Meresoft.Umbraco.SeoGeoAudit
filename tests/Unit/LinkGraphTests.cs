using System.Collections.Concurrent;
using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using NSubstitute;
using Umbraco.Cms.Core.Models.PublishedContent;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class LinkGraphTests
{
    private const string Origin = "https://example.test";
    private readonly ConcurrentQueue<string> requests = [];

    private sealed record Findings(AuditStatus Orphans, string[] Unlinked, AuditStatus Depth, string[] Far, AuditStatus Inbound, string[] Single);

    /// <summary>Audits a site of the given pages. "→" is a redirect. The first page is the home page.</summary>
    private async Task<Findings> AuditAsync((string Path, string Body)[] audited, Dictionary<string, string>? other = null,
        int maxExtra = 500, long maxBytes = 64 << 20)
    {
        var bodies = audited.ToDictionary(p => p.Path, p => p.Body);
        foreach (var (path, body) in other ?? []) bodies[path] = body;
        using var cache = new AuditRunCache(new HttpClient(new MockHttpHandler
        {
            Handler = request =>
            {
                var path = request.RequestUri!.PathAndQuery;
                requests.Enqueue(path);
                if (!bodies.TryGetValue(path, out var body)) return AuditContextBuilder.Response("", status: HttpStatusCode.NotFound);
                if (!body.StartsWith('→')) return AuditContextBuilder.Response(body);
                var response = AuditContextBuilder.Response("", status: HttpStatusCode.MovedPermanently);
                response.Headers.Location = new Uri(body[1..], UriKind.Relative);
                return response;
            }
        }));
        var signals = cache.Pages.Signals;
        var graph = signals.Graph = new LinkGraph(maxBytes, maxExtra);
        foreach (var (path, _) in audited)
        {
            signals.Track(Origin + path);
            graph.Add(new LinkGraph.Page(Origin + path, 1, Origin, path == audited[0].Path));
        }
        using var http = cache.Client("en-US");
        await graph.CompleteAsync(http, url => signals.State(url) == PageState.Unread, uri => uri.AbsolutePath.StartsWith("/private"), () => false, default);
        var root = Substitute.For<IPublishedContent>();
        root.Id.Returns(1);
        var ctx = new AuditContext
        {
            Url = Origin + "/", SiteDomain = Origin, Culture = "en-US", Page = root, Http = http,
            Services = Substitute.For<IServiceProvider>(), Thresholds = new Dictionary<string, string>()
        };
        async Task<(AuditStatus, string[])> RunAsync(IAuditCheck check)
        {
            var result = await check.ExecuteAsync(ctx, default);
            return (result.Status, Violations.Read(result.DetailsJson)?.Items.Select(i => new Uri(i.Target).PathAndQuery + (i.Note?.StartsWith("from") == false ? " " + i.Note : "")).ToArray() ?? []);
        }
        var (orphans, depth, single) = (await RunAsync(new OrphanPagesCheck()), await RunAsync(new PageDepthCheck()), await RunAsync(new SingleLinkCheck()));
        return new(orphans.Item1, orphans.Item2, depth.Item1, depth.Item2, single.Item1, single.Item2);
    }

    private static string Links(params string[] targets) => string.Concat(targets.Select(t => $"<a href='{t}'>x</a>"));

    [Fact]
    public async Task ListsPagesWithoutLinksWithOneLinkAndFarFromHome()
    {
        var found = await AuditAsync(
        [
            ("/", Links("/a", "/b")), ("/a", Links("/", "/b", "/1")), ("/b", Links("/a", "/b")),
            ("/1", Links("/2")), ("/2", Links("/3")), ("/3", Links("/4")), ("/4", ""), ("/alone", Links("/alone", "/"))
        ]);
        Assert.Equal(["/alone"], found.Unlinked);
        Assert.Equal(["/3 4 clicks", "/4 5 clicks"], found.Far);
        Assert.Equal(["/1", "/2", "/3", "/4"], found.Single);
        Assert.Equal(8, requests.Count);
    }

    [Fact]
    public async Task ReportsLinkedPagesThatHomeDoesNotReach()
    {
        var found = await AuditAsync([("/", Links("/a")), ("/a", Links("/")), ("/x", Links("/y")), ("/y", Links("/x"))]);
        Assert.Equal(AuditStatus.Passed, found.Orphans);
        Assert.Equal(["/x no path from the home page", "/y no path from the home page"], found.Far);
    }

    /// <summary>Old articles are often linked only from later pages of a list.</summary>
    [Fact]
    public async Task FollowsListPagesAndRedirectsThatAreNotAudited()
    {
        var found = await AuditAsync(
            [("/", Links("/news")), ("/news", Links("/", "/news?page=2", "/news/archive")), ("/old", Links("/")), ("/older", Links("/")), ("/moved", Links("/"))],
            new() { ["/news?page=2"] = Links("/old", "/news"), ["/news/archive"] = Links("/older", "/before"), ["/before"] = "→/moved" });
        Assert.Equal(AuditStatus.Passed, found.Orphans);
        Assert.Equal(["/moved 4 clicks"], found.Far);
        // The second page of the list is still the same list.
        Assert.Equal(["/news", "/old", "/older", "/moved"], found.Single);
    }

    [Fact]
    public async Task HomeMayLeadToPagesThroughAddressesThatAreNotAudited() => Assert.Equal(AuditStatus.Passed,
        (await AuditAsync([("/", Links("/start")), ("/a", "")], new() { ["/start"] = Links("/a") })).Orphans);

    [Theory]
    [InlineData("http://EXAMPLE.test/News/")]
    [InlineData("/news?utm_source=x#top")]
    [InlineData("//example.test/n%65ws")]
    public async Task LinksMayDifferFromThePublishedAddress(string link)
    {
        Assert.Equal(AuditStatus.Passed, (await AuditAsync([("/", Links(link)), ("/news", "")])).Orphans);
        Assert.Equal(2, requests.Count);
    }

    [Fact]
    public async Task DoesNotOpenFilesExcludedPathsOrNofollowAddresses()
    {
        await AuditAsync([("/", Links("/a", "/private/x", "/file.pdf", "https://other.test/x") + "<a href='/logout' rel='nofollow'>x</a>"), ("/a", "")]);
        Assert.Equal(["/", "/a"], requests.Order());
    }

    [Fact]
    public async Task NoindexAndFailedPagesAreNotReported()
    {
        var found = await AuditAsync([("/", Links("/a")), ("/a", ""), ("/hidden", "<meta name=robots content=noindex>"), ("/loop", "→/loop")]);
        Assert.Equal(AuditStatus.Passed, found.Orphans);
    }

    [Fact]
    public async Task UnreadLinksNeverBecomeFindings()
    {
        // Every address leads to a new one, as in a calendar.
        var endless = Enumerable.Range(0, 20).ToDictionary(i => "/day?n=" + i, i => Links("/day?n=" + (i + 1)));
        var site = new[] { ("/", Links("/a", "/day?n=0")), ("/a", Links("/")), ("/alone", "") };
        Assert.Equal(AuditStatus.Skipped, (await AuditAsync(site, endless, maxExtra: 5)).Orphans);
        Assert.Equal(AuditStatus.Skipped, (await AuditAsync(site, maxBytes: 100)).Orphans);
        // Nothing to report stays a pass.
        Assert.Equal(AuditStatus.Passed, (await AuditAsync(site[..2], endless, maxExtra: 5)).Orphans);
    }

    [Fact]
    public async Task NavigationAddedByScriptsIsNotJudged()
    {
        var found = await AuditAsync([("/", "<div id=app></div>"), ("/a", ""), ("/b", "")]);
        Assert.Equal([AuditStatus.Skipped, AuditStatus.Skipped, AuditStatus.Skipped], [found.Orphans, found.Depth, found.Inbound]);
        Assert.Equal(AuditStatus.NotApplicable, (await AuditAsync([("/", "")])).Orphans);
    }

    [Fact]
    public async Task OutsideASiteAuditNothingIsKnown() => Assert.Equal(AuditStatus.NotApplicable,
        (await new OrphanPagesCheck().ExecuteAsync(AuditContextBuilder.WithHtml(""), default)).Status);
}
