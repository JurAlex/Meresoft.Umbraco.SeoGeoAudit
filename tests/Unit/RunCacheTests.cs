using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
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

    // Pages that together exceed the 32 MiB response budget, so an earlier page is gone when a check returns to it.
    private static (AuditRunCache Cache, Dictionary<string, int> Calls) LargeSite(int pages, Func<int, string> html)
    {
        var calls = new Dictionary<string, int>();
        var links = string.Concat(Enumerable.Range(1, pages).Select(i => $"<url><loc>https://example.test/{i}</loc></url>"));
        return (Cache(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            calls[path] = calls.GetValueOrDefault(path) + 1;
            return AuditContextBuilder.Response(path == "/sitemap.xml" ? $"<urlset>{links}</urlset>" : html(int.Parse(path[1..])));
        }), calls);
    }

    private static async Task<CheckResult> ExecuteAsync(IAuditCheck check, HttpClient http, int page = 1)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        return await check.ExecuteAsync(new AuditContext { Url = $"https://example.test/{page}", SiteDomain = "https://example.test",
            Culture = "en", Services = services, Http = http, Thresholds = new Dictionary<string, string>() }, default);
    }

    [Theory]
    [InlineData(0, AuditStatus.Passed)]
    [InlineData(3, AuditStatus.Failed)]
    public async Task IndexabilityReusesPagesReadForTheDuplicateIndex(int noindex, AuditStatus expected)
    {
        var padding = $"<!--{new string('x', 4 << 20)}-->";
        var (cache, calls) = LargeSite(12, i =>
            $"<title>Page {i}</title><meta name=robots content={(i <= noindex ? "noindex" : "index")}>{padding}");
        using var owned = cache;
        using var http = cache.Client("en");
        Assert.Equal(AuditStatus.Passed, (await ExecuteAsync(new TitleUniqueCheck(), http, 12)).Status);
        var result = await ExecuteAsync(new SitemapIndexBloatCheck(), http, 12);
        Assert.Equal(expected, result.Status);
        if (noindex > 0) Assert.StartsWith("3 of 12 sitemap URLs", result.Message);
        // The audited page is also read directly by the title check.
        Assert.All(calls.Where(c => c.Key != "/12"), c => Assert.Equal(1, c.Value));
    }

    [Fact]
    public async Task IndexabilityWorksWithoutTheDuplicateIndex()
    {
        var (cache, calls) = LargeSite(2, i => i == 2 ? "<meta name=robots content=noindex>" : "");
        using var owned = cache;
        using var http = cache.Client("en");
        Assert.StartsWith("1 of 2 sitemap URLs", (await ExecuteAsync(new SitemapIndexBloatCheck(), http)).Message);
        Assert.All(calls, c => Assert.Equal(1, c.Value));
    }

    [Fact]
    public async Task OversizedDuplicateIndexIsBuiltOnce()
    {
        // Two bytes per character: nine descriptions exceed 128 MiB.
        var (cache, calls) = LargeSite(10, i =>
            $"<title>Page {i}</title><meta name=description content='{i}{new string('x', 8 << 20)}'><main>one two three four five six</main>");
        using var owned = cache;
        using var http = cache.Client("en");
        IAuditCheck[] checks = [new TitleUniqueCheck(), new DescriptionUniqueCheck(), new DuplicateCheck()];
        foreach (var check in checks)
        {
            var result = await ExecuteAsync(check, http, 10);
            Assert.Equal((AuditStatus.Error, nameof(InvalidDataException)), (result.Status, result.Message));
            Assert.Equal("Duplicate index exceeds 128 MiB", result.Exception?.Message);
        }
        Assert.All(calls.Where(c => c.Key != "/10"), c => Assert.Equal(1, c.Value));
    }

    [Fact]
    public async Task LongTextsDoNotStopTheComparisonOfTitles()
    {
        var (cache, _) = LargeSite(6, i => $"<title>{(i > 4 ? "Same" : "Page " + i)}</title><main>{string.Join(' ', Enumerable.Range(0, 400).Select(w => $"w{i}x{w}"))}</main>");
        using var owned = cache;
        using var http = cache.Client("en");
        var ctx = new AuditContext
        {
            Url = "https://example.test/6", SiteDomain = "https://example.test", Culture = "en", Http = http,
            Services = new ServiceCollection().BuildServiceProvider(), Thresholds = new Dictionary<string, string>()
        };
        var index = await DuplicateContentIndex.GetAsync(ctx, default, 200_000);
        Assert.Equal("https://example.test/5", index.Duplicate(new Uri(ctx.Url), "Same", true));
        Assert.Throws<InvalidDataException>(() => index.Similar(new Uri(ctx.Url), [], default));
    }
}
