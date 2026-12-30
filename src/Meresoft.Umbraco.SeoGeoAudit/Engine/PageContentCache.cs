using System.Net;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal sealed class PageContentCache(HttpClient transport) : IDisposable
{
    private sealed record Snapshot(HttpStatusCode Status, Uri Url, byte[] Body,
        KeyValuePair<string, string[]>[] Headers, KeyValuePair<string, string[]>[] ContentHeaders, Uri? Location)
    {
        public long Weight => (int)Status is >= 200 and < 400 ? Body.LongLength + 4096 : 0;

        public HttpResponseMessage Copy(HttpMethod method)
        {
            var response = new HttpResponseMessage(Status)
            {
                RequestMessage = new HttpRequestMessage(method, Url),
                Content = new ByteArrayContent((byte[])Body.Clone())
            };
            foreach (var h in Headers) response.Headers.TryAddWithoutValidation(h.Key, h.Value);
            foreach (var h in ContentHeaders) response.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
            return response;
        }
    }

    internal PageSignals Signals { get; } = new();

    private long requests;
    internal long Requests => Interlocked.Read(ref requests);
    internal long Hits => entries.Hits;
    private readonly BoundedCache<Snapshot> entries = new(32 << 20);
    private readonly HttpRequestLimiter[] limits = Enumerable.Range(0, 64).Select(_ => new HttpRequestLimiter()).ToArray();

    private async Task<Snapshot> FetchAsync(Uri uri, string culture, HttpMethod method, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.AcceptLanguage.ParseAdd(culture);
        Interlocked.Increment(ref requests);
        using var response = await transport.SendAsync(request, ct);
        var body = await response.Content.ReadAsByteArrayAsync(ct);
        return new Snapshot(response.StatusCode, response.RequestMessage?.RequestUri ?? uri, body,
            response.Headers.NonValidated.Select(h => KeyValuePair.Create(h.Key, h.Value.ToArray())).ToArray(),
            response.Content.Headers.NonValidated.Select(h => KeyValuePair.Create(h.Key, h.Value.ToArray())).ToArray(),
            response.Headers.Location);
    }

    /// <summary>Asks for the status only. The body is not read and nothing is cached.</summary>
    internal Task<LinkProbes.Answer> AskAsync(Uri uri, string culture, HttpMethod method, CancellationToken ct) =>
        Limiter(uri).SendAsync(async () =>
        {
            using var request = new HttpRequestMessage(method, uri);
            request.Headers.AcceptLanguage.ParseAdd(culture);
            Interlocked.Increment(ref requests);
            using var response = await transport.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var status = (int)response.StatusCode;
            return new LinkProbes.Answer(status, status is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location
                ? new Uri(uri, location) : null, response.Content.Headers.ContentType?.MediaType);
        }, ct);

    private HttpRequestLimiter Limiter(Uri uri) => limits[StringComparer.OrdinalIgnoreCase.GetHashCode(uri.IdnHost) & 63];

    internal sealed class Handler(PageContentCache cache, string culture, bool follow) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var page = request.RequestUri!;
            if (!follow || request.Method != HttpMethod.Get || !cache.Signals.Pending(page)) return await LoadAsync(request, ct);
            HttpResponseMessage response;
            try
            {
                response = await LoadAsync(request, ct);
            }
            catch
            {
                cache.Signals.Failed(page);
                throw;
            }
            // Reading buffered content leaves it available to the caller.
            await cache.Signals.ReadAsync(page, response, ct);
            return response;
        }

        private async Task<HttpResponseMessage> LoadAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            for (var hop = 0; hop <= 50; hop++)
            {
                if (uri.Scheme is not ("http" or "https")) throw new HttpRequestException("Unsupported redirect");
                var limiter = cache.Limiter(uri);
                var snapshot = await cache.entries.GetAsync((uri.AbsoluteUri, culture, request.Method, follow),
                    () => limiter.SendAsync(() => cache.FetchAsync(uri, culture, request.Method, ct), ct), s => s.Weight, ct);
                if (!follow || snapshot.Location is null || (int)snapshot.Status is not (301 or 302 or 303 or 307 or 308))
                    return snapshot.Copy(request.Method);
                var next = new Uri(uri, snapshot.Location);
                if (uri.Scheme == "https" && next.Scheme == "http") return snapshot.Copy(request.Method);
                uri = next;
            }
            throw new HttpRequestException("Too many redirects");
        }
    }

    public void Dispose()
    {
        entries.Dispose();
        foreach (var limit in limits) limit.Dispose();
    }
}
