using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;

/// <summary>Queries verified properties and maintains an encrypted OAuth grant.</summary>
public sealed class GoogleSearchConsoleClient(
    IOptions<SeoGeoAuditOptions> options, IHttpClientFactory httpFactory,
    IDataProtectionProvider protection, ILogger<GoogleSearchConsoleClient> logger)
{
    private const string Sites = "https://www.googleapis.com/webmasters/v3/sites";
    private const string TokenKey = "GoogleSearchConsole.OAuth.v1";
    private readonly IDataProtector _protector = protection.CreateProtector("Meresoft.SeoGeoAudit." + TokenKey);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IServiceScopeFactory? _scopes;
    private SeoGeoAuditOptions.GoogleSearchConsoleOptions Settings =>
        options.Value.Integrations.GoogleSearchConsole;
    private readonly Configuration.ExternalServicesOptions _resources = new();
    private string? _generativeScope;
    private sealed record Grant(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

    // DI selects this overload so the singleton never retains a scoped database context.
    public GoogleSearchConsoleClient(IOptions<SeoGeoAuditOptions> options, IHttpClientFactory httpFactory,
        IDataProtectionProvider protection, ILogger<GoogleSearchConsoleClient> logger, IServiceScopeFactory scopes,
        IOptions<Configuration.ExternalServicesOptions>? resources = null)
        : this(options, httpFactory, protection, logger)
    {
        _scopes = scopes;
        _resources = resources?.Value ?? new();
    }

    internal async Task ExchangeAsync(string code, string verifier, string redirectUri, int userId, CancellationToken ct)
    {
        await AuthorizeAsync(new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code,
            ["code_verifier"] = verifier, ["redirect_uri"] = redirectUri
        }, userId, ct);
    }

    private async Task<string?> AuthorizeAsync(Dictionary<string, string>? exchange, int? userId, CancellationToken ct, string? rejected = null)
    {
        if (_scopes is null)
            throw new InvalidOperationException("Register the Search Console client with a database service scope.");
        await _gate.WaitAsync(ct);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            var row = await db.AuditSettings.SingleOrDefaultAsync(
                s => s.SiteId == null && s.Culture == null && s.Key == TokenKey, ct);
            string? refresh = null;
            if (exchange is null)
            {
                if (row is null) return null;
                var stored = JsonSerializer.Deserialize<Grant>(_protector.Unprotect(JsonSerializer.Deserialize<string>(row.ValueJson)!))!;
                if (stored.AccessToken != rejected && stored.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                    return stored.AccessToken;
                refresh = stored.RefreshToken;
                exchange = new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh };
            }

            exchange["client_id"] = Settings.ClientId;
            exchange["client_secret"] = Settings.ClientSecret;
            using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, "https://oauth2.googleapis.com/token")
            {
                Content = new FormUrlEncodedContent(exchange)
            }, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            TokenResponse token;
            try
            {
                token = NewtonsoftJsonSerializer.Instance.Deserialize<TokenResponse>(body);
            }
            catch (Newtonsoft.Json.JsonException)
            {
                throw new HttpRequestException("Invalid OAuth response.");
            }
            refresh = token?.RefreshToken ?? refresh;
            if (string.IsNullOrEmpty(token?.AccessToken) || string.IsNullOrEmpty(refresh))
                throw new HttpRequestException("Incomplete OAuth grant.");

            var grant = new Grant(token.AccessToken, refresh, DateTimeOffset.UtcNow.AddSeconds(token.ExpiresInSeconds ?? 3600));
            var encrypted = JsonSerializer.Serialize(_protector.Protect(JsonSerializer.Serialize(grant)));
            if (row is null)
            {
                row = new AuditSetting { Id = Guid.NewGuid(), Key = TokenKey, ValueJson = encrypted };
                db.AuditSettings.Add(row);
            }
            row.ValueJson = encrypted;
            row.UpdatedAtUtc = DateTime.UtcNow;
            row.UpdatedByUserId = userId ?? row.UpdatedByUserId;
            await db.SaveChangesAsync(ct);
            return grant.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> create, CancellationToken ct)
    {
        using var http = httpFactory.CreateClient(nameof(GoogleSearchConsoleClient));
        for (var attempt = 0; ; attempt++)
        {
            using var request = create();
            var delay = TimeSpan.FromMilliseconds(500 * (1 << attempt));
            try
            {
                var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode)
                    return response;
                using (response)
                {
                    if (attempt >= 3 || ((int)response.StatusCode < 500 &&
                        response.StatusCode is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)))
                        throw new HttpRequestException("Google request failed.", null, response.StatusCode);
                    var header = response.Headers.RetryAfter;
                    var retry = header?.Delta ?? (header?.Date - DateTimeOffset.UtcNow);
                    if (retry > TimeSpan.FromSeconds(30))
                        throw new HttpRequestException("Retry postponed.", null, response.StatusCode);
                    if (retry > delay) delay = retry.Value;
                }
            }
            catch (HttpRequestException ex) when (ex.StatusCode is null && attempt < 3) { }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested && attempt < 3) { }

            logger.LogWarning("Retrying Search Console request, attempt {Retry} of 3", attempt + 1);
            await Task.Delay(delay, ct);
        }
    }

    private async Task<JsonElement> RequestAsync(string url, object? payload, CancellationToken ct)
    {
        var access = await AuthorizeAsync(null, null, ct) ?? throw new InvalidOperationException("Search Console is not connected.");
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using var response = await SendAsync(() =>
                {
                    var request = new HttpRequestMessage(payload is null ? HttpMethod.Get : HttpMethod.Post, url);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                    if (payload is not null) request.Content = JsonContent.Create(payload);
                    return request;
                }, ct);
                return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            }
            catch (HttpRequestException ex) when (attempt == 0 && ex.StatusCode == HttpStatusCode.Unauthorized)
            {
                access = await AuthorizeAsync(null, null, ct, access) ?? throw new InvalidOperationException("Grant expired.");
            }
        }
    }

    public async Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct)
    {
        var json = await RequestAsync(Sites, null, ct);
        if (!json.TryGetProperty("siteEntry", out var entries)) return [];
        return entries.EnumerateArray()
            .Where(s => s.TryGetProperty("permissionLevel", out var level) && level.GetString() is "siteOwner" or "siteFullUser" or "siteRestrictedUser")
            .Select(s => s.GetProperty("siteUrl").GetString()!).ToArray();
    }

    internal async Task<string?> PropertyAsync(string url, CancellationToken ct)
    {
        var sites = await ListSitesAsync(ct);
        if (url.StartsWith("sc-domain:", StringComparison.OrdinalIgnoreCase))
            return sites.Contains(url, StringComparer.OrdinalIgnoreCase) ? url : null;
        var page = new Uri(url);
        bool Covers(string site)
        {
            if (site.StartsWith("sc-domain:", StringComparison.OrdinalIgnoreCase))
                return Checks.Geo.GeoHelpers.MatchesHost(page.IdnHost, site[10..]);
            return Uri.TryCreate(site, UriKind.Absolute, out var prefix) &&
                prefix.GetLeftPart(UriPartial.Authority) == page.GetLeftPart(UriPartial.Authority) &&
                page.AbsolutePath.StartsWith(prefix.AbsolutePath, StringComparison.Ordinal);
        }
        var mapping = _resources.Match(url);
        if (mapping == null && _resources.Sites.Values.Any(s => page.IdnHost.Equals(s.Domain, StringComparison.OrdinalIgnoreCase)))
            return null;
        var selected = mapping?.Value.SearchConsoleProperty;
        if (!string.IsNullOrWhiteSpace(selected))
            return sites.Contains(selected, StringComparer.Ordinal) && Covers(selected) ? selected : null;
        return sites.Where(Covers).OrderByDescending(s => s.Length).FirstOrDefault();
    }

    private Task<JsonElement> QueryAsync(string site, object payload, CancellationToken ct) =>
        RequestAsync($"{Sites}/{Uri.EscapeDataString(site)}/searchAnalytics/query", payload, ct);

    private static decimal Metric(JsonElement row, string key) =>
        row.TryGetProperty(key, out var value) && value.TryGetDecimal(out var number) && number >= 0
            ? number : throw new JsonException("Invalid metric.");

    internal async Task<object?> DailyAsync(string url, CancellationToken ct)
    {
        if (await PropertyAsync(url, ct) is not { } site) return null;
        var end = DateTime.UtcNow.Date.AddDays(-1);
        var startDate = end.AddDays(-27).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var endDate = end.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var expression = "^https?://" + System.Text.RegularExpressions.Regex.Escape(new Uri(url).Authority) + "/";
        var filter = new { dimension = "page", @operator = "includingRegex", expression };
        var json = await QueryAsync(site, new
        {
            startDate, endDate, type = "web", dimensions = new[] { "date" },
            dimensionFilterGroups = new[] { new { filters = new[] { filter } } }
        }, ct);
        if (!json.TryGetProperty("rows", out var rows) || rows.GetArrayLength() == 0) return null;
        var days = rows.EnumerateArray().Select(row => new
        {
            date = row.GetProperty("keys")[0].GetString() ?? throw new JsonException(),
            clicks = Metric(row, "clicks"), impressions = Metric(row, "impressions"),
            ctr = Metric(row, "ctr"), position = Metric(row, "position")
        }).OrderBy(d => d.date, StringComparer.Ordinal).ToArray();
        var clicks = days.Sum(d => d.clicks);
        var impressions = days.Sum(d => d.impressions);
        return new
        {
            days, startDate, endDate, clicks, impressions,
            ctr = impressions == 0 ? (decimal?)null : clicks / impressions,
            position = impressions == 0 ? (decimal?)null : days.Sum(d => d.position * d.impressions) / impressions
        };
    }

    public async Task<GscData?> GetUrlDataAsync(string url, DateTime from, DateTime to, CancellationToken ct)
    {
        var site = await PropertyAsync(url, ct) ?? throw new InvalidOperationException("No matching Search Console property.");
        var json = await QueryAsync(site, new
        {
            startDate = from.ToString("yyyy-MM-dd"), endDate = to.ToString("yyyy-MM-dd"),
            dimensionFilterGroups = new[] { new { filters = new[] { new { dimension = "page", @operator = "equals", expression = url } } } }
        }, ct);
        if (!json.TryGetProperty("rows", out var rows) || rows.GetArrayLength() == 0)
            return null;
        var row = rows[0];
        return new GscData((int)Metric(row, "impressions"), (int)Metric(row, "clicks"), Metric(row, "ctr"), Metric(row, "position"));
    }

    // The generated SDK exposes scope as a string. Only request a generative scope
    // advertised by the API, never substitute overall web impressions.
    private async Task<string?> GenerativeScopeAsync(CancellationToken ct)
    {
        if (_generativeScope is not null) return _generativeScope;
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get,
            "https://searchconsole.googleapis.com/$discovery/rest?version=v1"), ct);
        var discovery = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        var properties = discovery.GetProperty("schemas").GetProperty("SearchAnalyticsQueryRequest").GetProperty("properties");
        if (!properties.TryGetProperty("scope", out var scope) || !scope.TryGetProperty("enum", out var values))
            return null;
        scope.TryGetProperty("enumDescriptions", out var descriptions);
        for (var i = 0; i < values.GetArrayLength(); i++)
        {
            var name = values[i].GetString()!;
            var description = descriptions.ValueKind == JsonValueKind.Array && descriptions.GetArrayLength() > i
                ? descriptions[i].GetString() : null;
            if (name.Contains("generative", StringComparison.OrdinalIgnoreCase) ||
                description?.StartsWith("Performance in generative AI", StringComparison.OrdinalIgnoreCase) == true)
                return _generativeScope = name;
        }
        return null;
    }

    public async Task<GscGenerativeData?> GetGenerativeAiReportAsync(
        string siteUrl, DateTime from, DateTime to, CancellationToken ct)
    {
        try
        {
            var site = await PropertyAsync(siteUrl, ct);
            if (site is null || await GenerativeScopeAsync(ct) is not { } scope) return null;
            var json = await QueryAsync(site, new
            {
                startDate = from.ToString("yyyy-MM-dd"), endDate = to.ToString("yyyy-MM-dd"),
                type = "web", scope
            }, ct);
            if (!json.TryGetProperty("rows", out var rows) || rows.GetArrayLength() == 0)
                return null;
            var row = rows[0];
            var citations = new List<string>();
            if (row.TryGetProperty("citations", out var links) && links.ValueKind == JsonValueKind.Array)
                citations.AddRange(links.EnumerateArray().Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString()!));
            return new GscGenerativeData((int)Metric(row, "impressions"), row.TryGetProperty("brandMentions", out _) ? (int)Metric(row, "brandMentions") : 0, citations);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidOperationException or KeyNotFoundException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogInformation("Search Console generative report unavailable ({Reason})", ex.GetType().Name);
            throw new HttpRequestException("Search Console unavailable or invalid response.");
        }
    }
}
