using System.Net;
using FluentAssertions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.PageSpeedInsights;
using Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests;

/// <summary>The request URI carries the API key, so neither logs nor rethrown exceptions may include it.</summary>
public sealed class PageSpeedLoggingTests
{
    private const string Key = "fixture-api-key";
    private readonly CapturingLogger<PageSpeedInsightsClient> _log = new();

    private PageSpeedInsightsClient Client(Func<HttpRequestMessage, HttpResponseMessage> handler)
    {
        var options = new SeoGeoAuditOptions();
        options.Integrations.PageSpeedInsights.Enabled = true;
        options.Integrations.PageSpeedInsights.ApiKey = Key;
        var http = Substitute.For<IHttpClientFactory>();
        http.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new MockHttpHandler { Handler = handler }));
        return new PageSpeedInsightsClient(Options.Create(options), http, new MemoryCache(new MemoryCacheOptions()), _log);
    }

    [Fact]
    public async Task ProviderFailureLogsTypeAndStatusOnly()
    {
        var report = await Client(request => throw new HttpRequestException($"Failed: {request.RequestUri}", null, HttpStatusCode.Forbidden))
            .GetAsync("https://example.test", "mobile", default);
        report.HasErrors.Should().BeTrue();
        _log.Entries.Should().ContainSingle().Which.Should()
            .Contain(nameof(HttpRequestException)).And.Contain("Forbidden").And.NotContain(Key);
    }

    [Fact]
    public async Task CancellationDoesNotCarryTheRequestToTheRunLog()
    {
        using var stop = new CancellationTokenSource();
        var client = Client(request =>
        {
            stop.Cancel();
            throw new OperationCanceledException($"Cancelled: {request.RequestUri}", stop.Token);
        });
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetAsync("https://example.test", "mobile", stop.Token));
        error.ToString().Should().NotContain(Key);
        _log.Entries.Should().BeEmpty();
    }
}
