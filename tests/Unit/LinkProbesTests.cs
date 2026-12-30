using System.Collections.Concurrent;
using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class LinkProbesTests
{
    private static readonly Uri Address = new("https://example.test/a");
    private readonly ConcurrentQueue<HttpMethod> requests = [];

    private AuditRunCache Cache(HttpStatusCode? status) => new(new HttpClient(new MockHttpHandler
    {
        Handler = request =>
        {
            requests.Enqueue(request.Method);
            return status is { } code ? AuditContextBuilder.Response("", status: code) : throw new HttpRequestException("No answer");
        }
    }));

    [Theory]
    [InlineData(HttpStatusCode.OK, 1)]
    [InlineData(HttpStatusCode.NotFound, 2)]
    [InlineData(null, 1)]
    public async Task EveryAnswerIsRemembered(HttpStatusCode? status, int expected)
    {
        using var cache = Cache(status);
        for (var i = 0; i < 3; i++) await cache.Links.OpenAsync(Address, i == 0 ? "en-US" : "fr-FR", cache.Links.Start(), default);
        Assert.Equal(expected, requests.Count);
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(60, 0)]
    public async Task NoNewAddressIsRequestedWhenTimeRunsOut(int audit, int check)
    {
        using var cache = Cache(HttpStatusCode.NotFound);
        Assert.Equal(LinkProbes.State.Broken, (await cache.Links.OpenAsync(Address, "en-US", cache.Links.Start(), default)).State);
        cache.Links.Limit(TimeSpan.FromMinutes(audit), TimeSpan.FromMinutes(check));
        var late = cache.Links.Start();
        Assert.Equal(LinkProbes.State.Unknown, (await cache.Links.OpenAsync(new("https://example.test/b"), "en-US", late, default)).State);
        // An address that has already answered is still reported.
        Assert.Equal(LinkProbes.State.Broken, (await cache.Links.OpenAsync(Address, "en-US", late, default)).State);
        Assert.Equal(2, requests.Count);
    }

    [Fact]
    public async Task PageThatWasReadIsNotRequestedAgain()
    {
        using var cache = Cache(HttpStatusCode.OK);
        cache.Pages.Signals.Track(Address.AbsoluteUri);
        using (var http = cache.Client("en-US")) (await http.GetAsync(Address)).Dispose();
        Assert.Equal(LinkProbes.State.Opens, (await cache.Links.OpenAsync(Address, "en-US", cache.Links.Start(), default)).State);
        Assert.Equal([HttpMethod.Get], requests);
    }

    [Fact]
    public async Task ConcurrentReservationsRespectTheRunLimitAndCancellation()
    {
        using var cache = Cache(HttpStatusCode.OK);
        cache.Links.Budget.MaxLinkTargetsPerRun = 3;
        var late = cache.Links.Start();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cache.Links.OpenAsync(Address, "en", late, new CancellationToken(true)));
        var results = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(() =>
            cache.Links.OpenAsync(new Uri(Address, $"/{i % 10}"), "en", late, default))));
        Assert.Equal(3, requests.Count);
        Assert.Equal(30, results.Count(r => r.State == LinkProbes.State.Opens));
        Assert.Equal(70, results.Count(r => r.State == LinkProbes.State.Unknown));
    }
}
