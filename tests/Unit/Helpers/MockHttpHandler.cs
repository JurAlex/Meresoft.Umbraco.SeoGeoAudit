namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;

public sealed class MockHttpHandler : HttpMessageHandler
{
    public required Func<HttpRequestMessage, HttpResponseMessage> Handler { get; init; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var response = Handler(request);
        response.RequestMessage ??= request;
        return Task.FromResult(response);
    }
}
