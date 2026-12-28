using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class RunCacheTests
{
    private static AuditRunCache Cache(Func<HttpRequestMessage, HttpResponseMessage> handler) =>
        new(new HttpClient(new MockHttpHandler { Handler = handler }));

    [Fact]
    public async Task ShareInFlightEvenWhenAdmissionFailsAndAllowWaiterCancellation()
    {
        using var cache = new BoundedCache<string>(1);
        using var waiter = new CancellationTokenSource();
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task<string> Read(CancellationToken ct = default) =>
            cache.GetAsync("page", () => ++calls == 1 ? gate.Task : Task.FromResult("fresh"), _ => 2, ct);
        var first = Read();
        var cancelled = Read(waiter.Token);
        var second = Read();
        await waiter.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        gate.SetResult("shared");
        Assert.Equal("shared", await first);
        Assert.Equal("shared", await second);
        Assert.Equal(1, calls);
        Assert.Equal("fresh", await Read());
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task OwnerCancellationDoesNotCancelOtherCallers()
    {
        using var cache = new BoundedCache<string>(10);
        using var owner = new CancellationTokenSource();
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = cache.GetAsync("page", () => gate.Task, _ => 1, owner.Token);
        var second = cache.GetAsync("page", () => Task.FromResult("retry"), _ => 1, default);
        await owner.CancelAsync();
        gate.SetCanceled(owner.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Equal("retry", await second.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task SharedFailureDoesNotPoisonNextRequest()
    {
        using var cache = new BoundedCache<string>(10);
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = cache.GetAsync("page", () => gate.Task, _ => 1, default);
        var second = cache.GetAsync("page", () => Task.FromResult("unexpected"), _ => 1, default);
        gate.SetException(new HttpRequestException());
        await Assert.ThrowsAsync<HttpRequestException>(() => first);
        await Assert.ThrowsAsync<HttpRequestException>(() => second);
        Assert.Equal("retry", await cache.GetAsync("page", () => Task.FromResult("retry"), _ => 1, default));
    }

    [Fact]
    public async Task KeysAndLifetimesAreIndependent()
    {
        int calls = 0;
        const string url = "https://example.test/a?q=1";
        HttpResponseMessage Fetch(HttpRequestMessage _) => new() { Content = new StringContent(Interlocked.Increment(ref calls).ToString()) };
        using (var cache = Cache(Fetch))
        {
            using var en = cache.Client("en");
            using var fr = cache.Client("fr");
            using var manual = cache.Client("en", false);
            var bodies = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => en.GetStringAsync(url)));
            Assert.All(bodies, body => Assert.Equal("1", body));
            using var first = await en.GetAsync(url);
            first.Headers.Add("X-Test", "a");
            using var second = await en.GetAsync(url);
            Assert.False(second.Headers.Contains("X-Test"));
            await fr.GetStringAsync(url);
            await manual.GetStringAsync(url);
            await en.GetStringAsync(url + "0");
            using var head = await en.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
            Assert.Equal(5, calls);
        }
        using var fresh = Cache(Fetch);
        using var next = fresh.Client("en");
        Assert.Equal("6", await next.GetStringAsync(url));
    }

    [Fact]
    public async Task RetryAfterFailureAndCancellation()
    {
        int calls = 0;
        using var cache = Cache(_ => ++calls switch
        {
            1 => throw new OperationCanceledException(),
            2 => new(HttpStatusCode.ServiceUnavailable),
            _ => AuditContextBuilder.Response("ok")
        });
        using var http = cache.Client("en");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.GetStringAsync(AuditContextBuilder.PageUrl));
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetStringAsync(AuditContextBuilder.PageUrl));
        Assert.Equal("ok", await http.GetStringAsync(AuditContextBuilder.PageUrl));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task OneHundredPagesShareOneMapAndDuplicateIndex()
    {
        int calls = 0;
        const string domain = "https://example.test";
        var links = string.Concat(Enumerable.Range(1, 100).Append(1).Select(i => $"<url><loc>{domain}/{i}</loc></url>"));
        using var cache = Cache(request =>
        {
            calls++;
            var path = request.RequestUri!.AbsolutePath;
            return AuditContextBuilder.Response(path switch
            {
                "/sitemap.xml" => $"<sitemapindex><loc>{domain}/sitemap.xml</loc><loc>{domain}/part.xml</loc></sitemapindex>",
                "/part.xml" => $"<urlset>{links}</urlset>",
                _ => "<title>Same</title><meta name='description' content='Shared'><main>one two three four five six</main>"
            });
        });
        using var http = cache.Client("en");
        using var services = new ServiceCollection().BuildServiceProvider();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        IAuditCheck[] checks = [new TitleUniqueCheck(), new DescriptionUniqueCheck(), new DuplicateCheck()];
        for (int i = 1; i <= 100; i++)
        {
            var ctx = new AuditContext { Url = $"{domain}/{i}", SiteDomain = domain, Culture = "en",
                Services = services, Http = http, Thresholds = new Dictionary<string, string>() };
            foreach (var check in checks)
                Assert.Equal(AuditStatus.Failed, (await check.ExecuteAsync(ctx, timeout.Token)).Status);
        }
        Assert.Equal(102, calls);
    }
}
