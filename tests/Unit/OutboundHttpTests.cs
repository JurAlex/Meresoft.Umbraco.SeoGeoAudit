using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

public sealed class OutboundHttpTests
{
    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("fe80::a", false)]
    [InlineData("fd00::a", false)]
    [InlineData("100.64.1.1", false)]
    [InlineData("172.31.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("168.63.129.16", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    public void AddressClassification(string address, bool expected) =>
        Assert.Equal(expected, OutboundHttp.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("http://localhost/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("https://[::ffff:172.16.0.1]/")]
    [InlineData("https://example.test:8090/")]
    [InlineData("https://name:password@example.test/")]
    [InlineData("ftp://example.test/")]
    public async Task DeniedBeforeDispatch(string url)
    {
        var stub = new Stub(_ => new());
        using var http = new HttpClient(new OutboundHttp.Guard(stub));
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync(url));
        Assert.Equal(0, stub.Calls);
    }

    [Fact]
    public async Task EveryRedirectIsCheckedIncludingCrossDomain()
    {
        var stub = new Stub(request =>
        {
            var target = request.RequestUri!.Host == "site.test" ? "https://cdn.test/fr" : "https://192.168.1.2/";
            return new(HttpStatusCode.Redirect) { Headers = { Location = new Uri(target) } };
        });
        using var cache = new AuditRunCache(new HttpClient(new OutboundHttp.Guard(stub)));
        using var http = cache.Client("fr-FR");
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync("https://site.test/"));
        Assert.Equal(2, stub.Calls);
    }

    [Fact]
    public async Task OversizeIsRejectedBeforeCaching()
    {
        var services = new ServiceCollection();
        var stub = new Stub(_ => new() { Content = new ByteArrayContent(new byte[OutboundHttp.MaxBytes + 1]) });
        services.AddHttpClient("test").SecureTransport().ConfigurePrimaryHttpMessageHandler(() => stub);
        await using var provider = services.BuildServiceProvider();
        using var cache = new AuditRunCache(provider.GetRequiredService<IHttpClientFactory>().CreateClient("test"));
        using var http = cache.Client("en-US");
        for (int i = 0; i < 2; i++)
            await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync("https://site.test/"));
        Assert.Equal(2, stub.Calls);
    }
}
