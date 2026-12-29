using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.PageSpeedInsights;

/// <summary>Retrieves and caches Lighthouse performance measurements for a URL and device strategy.</summary>
public sealed class PageSpeedInsightsClient(
    IOptions<SeoGeoAuditOptions> options,
    IHttpClientFactory httpFactory,
    IMemoryCache cache,
    ILogger<PageSpeedInsightsClient> logger) : IPageSpeedInsightsClient
{
    internal const string ClientName = "pagespeedonline.googleapis.com";
    private const string Endpoint = "https://www.googleapis.com/pagespeedonline/v5/runPagespeed";
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _pending = new();

    /// <summary>Returns the cached measurements, or an unavailable result if the request fails.</summary>
    public async Task<PsiResult> GetAsync(string url, string strategy, CancellationToken ct)
    {
        var settings = options.Value.Integrations.PageSpeedInsights;
        if (!settings.Enabled || string.IsNullOrWhiteSpace(settings.ApiKey))
            return PsiResult.Empty;

        ct.ThrowIfCancellationRequested();
        if (strategy is not ("mobile" or "desktop")) return PsiResult.Empty;
        var key = $"psi:{url}:{strategy}";
        try
        {
            if (cache.TryGetValue<PsiResult>(key, out var cached) && cached is not null)
                return cached;

            // Multiple performance checks can request the same Lighthouse report concurrently.
            var gate = _pending.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(ct);
            try
            {
                if (cache.TryGetValue<PsiResult>(key, out cached) && cached is not null)
                    return cached;

                var requestUrl = QueryHelpers.AddQueryString(Endpoint, new Dictionary<string, string?>
                {
                    ["url"] = url,
                    ["strategy"] = strategy,
                    ["key"] = settings.ApiKey,
                    ["category"] = "performance"
                });
                var result = await FetchAsync(requestUrl, ct);
                if (settings.CacheHours > 0)
                    cache.Set(key, result, TimeSpan.FromHours(settings.CacheHours));
                return result;
            }
            finally
            {
                _pending.TryRemove(new KeyValuePair<string, SemaphoreSlim>(key, gate));
                gate.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Callers log exceptions with their inner ones, so do not pass on anything that saw the request URI.
            throw new OperationCanceledException(ct);
        }
        catch (Exception ex)
        {
            // The request URI contains the API key. Never log the URI or exception message.
            logger.LogWarning("PageSpeed Insights unavailable ({ErrorType}, status {StatusCode})",
                ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
            return PsiResult.Empty;
        }
    }

    private async Task<PsiResult> FetchAsync(string requestUrl, CancellationToken ct)
    {
        using var http = httpFactory.CreateClient(ClientName);
        for (var attempt = 0; ; attempt++)
        {
            TimeSpan? retry = null;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(60));
                using var response = await http.GetAsync(requestUrl, timeout.Token);
                var header = response.Headers.RetryAfter;
                retry = header?.Delta ?? (header?.Date - DateTimeOffset.UtcNow);
                response.EnsureSuccessStatusCode();
                var json = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
                return Parse(json);
            }
            catch (Exception ex) when (attempt < 3 && !ct.IsCancellationRequested && IsTransient(ex))
            {
                logger.LogWarning("Retrying PageSpeed Insights request ({Retry}/3)", attempt + 1);
                var delay = TimeSpan.FromSeconds(1 << attempt);
                if (retry > TimeSpan.FromSeconds(30)) throw;
                await Task.Delay(retry > delay ? retry.Value : delay, ct);
            }
        }
    }

    private static bool IsTransient(Exception error) => error switch
    {
        OperationCanceledException => true,
        HttpRequestException http => http.StatusCode is null or HttpStatusCode.RequestTimeout
            or HttpStatusCode.TooManyRequests || (int)http.StatusCode >= 500,
        _ => false
    };

    private static PsiResult Parse(JsonElement json)
    {
        var lighthouse = json.GetProperty("lighthouseResult");
        if (lighthouse.TryGetProperty("runtimeError", out var error) && error.ValueKind == JsonValueKind.Object)
            throw new JsonException("Lighthouse reported a runtime error.");

        var audits = lighthouse.GetProperty("audits");
        decimal? Metric(string name) =>
            audits.TryGetProperty(name, out var audit) && audit.ValueKind == JsonValueKind.Object &&
            audit.TryGetProperty("numericValue", out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetDecimal(out var number) ? number : null;

        var result = new PsiResult(
            Lcp: Metric("largest-contentful-paint") / 1000m,
            Inp: Metric("interaction-to-next-paint") ?? Metric("experimental-interaction-to-next-paint"),
            Cls: Metric("cumulative-layout-shift"),
            Fcp: Metric("first-contentful-paint") / 1000m,
            Ttfb: Metric("server-response-time") / 1000m,
            HasErrors: false,
            ErrorMessage: null);

        if (result is { Lcp: null, Inp: null, Cls: null, Fcp: null, Ttfb: null })
            throw new JsonException("No performance measurements returned.");
        return result;
    }
}
