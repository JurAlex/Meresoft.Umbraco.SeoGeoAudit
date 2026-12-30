using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.Google;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.BusinessProfile;

/// <summary>Reads the configured Google location using a protected grant of that site: a Google sign-in or a supplied access token.</summary>
public sealed class BusinessProfileClient(AuditDbContext db, IDataProtectionProvider protection,
    IHttpClientFactory factory, IOptions<ExternalServicesOptions> resources, IOptions<SeoGeoAuditOptions> options,
    ILogger<BusinessProfileClient> logger)
    : IGeoBusinessProfile
{
    private const string TokenKey = "BusinessProfile.Access.v1";
    private const string GrantKey = "BusinessProfile.OAuth.v1";

    // Pages of an audit are read side by side. Only one of them renews the grant, and never over a newer one.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private string Unprotect(AuditSetting row, int site, SiteIntegration target) =>
        Protector(row.Key, site, target).Unprotect(JsonSerializer.Deserialize<string>(row.ValueJson)!);

    private IDataProtector Protector(string key, int site, SiteIntegration target) =>
        protection.CreateProtector(key, site.ToString(), target.Domain, target.BusinessLocation);

    private IQueryable<AuditSetting> Rows(int site) =>
        db.AuditSettings.Where(s => (s.Key == TokenKey || s.Key == GrantKey) && s.SiteId == site && s.Culture == null);

    internal static bool Valid(SiteIntegration target) =>
        Regex.IsMatch(target.BusinessLocation, @"\Alocations/[0-9]+\z") &&
        Uri.CheckHostName(target.Domain) == UriHostNameType.Dns;

    // Google access tokens are at most 2048 bytes long.
    internal static bool ValidToken(string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length <= 4096 && !token.Any(char.IsWhiteSpace);

    internal async Task StoreAsync(int site, string token, int user, CancellationToken ct)
    {
        var target = resources.Value.Sites[site];
        if (!Valid(target) || !ValidToken(token))
            throw new ArgumentException("Invalid location or access token.");
        await Gate.WaitAsync(ct);
        try { await SaveAsync(TokenKey, site, target, token, user, ct); }
        finally { Gate.Release(); }
    }

    internal async Task ExchangeAsync(int site, string code, string verifier, string redirectUri, int user, CancellationToken ct)
    {
        var target = resources.Value.Sites[site];
        var grant = await RequestAsync(GoogleTokens.Code(code, verifier, redirectUri), ct);
        await Gate.WaitAsync(ct);
        try { await SaveAsync(GrantKey, site, target, JsonSerializer.Serialize(grant), user, ct); }
        finally { Gate.Release(); }
    }

    private async Task<GoogleGrant> RequestAsync(Dictionary<string, string> exchange, CancellationToken ct)
    {
        var settings = options.Value.Integrations.GoogleBusinessProfile;
        using var http = factory.CreateClient(nameof(BusinessProfileClient));
        return await GoogleTokens.RequestAsync(http, exchange, settings.ClientId, settings.ClientSecret, logger, ct);
    }

    // A site has one credential: a new one of either kind replaces the previous one.
    private async Task SaveAsync(string key, int site, SiteIntegration target, string secret, int? user, CancellationToken ct)
    {
        var rows = await Rows(site).ToListAsync(ct);
        db.RemoveRange(rows.Where(r => r.Key != key));
        var row = rows.SingleOrDefault(r => r.Key == key);
        if (row == null)
        {
            row = new AuditSetting { Id = Guid.NewGuid(), Key = key, SiteId = site, ValueJson = "" };
            db.Add(row);
        }
        row.ValueJson = JsonSerializer.Serialize(Protector(key, site, target).Protect(secret));
        row.UpdatedAtUtc = DateTime.UtcNow;
        row.UpdatedByUserId = user ?? row.UpdatedByUserId;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Returns a usable access token, null without a credential. A grant is renewed when it expires or Google rejects it.</summary>
    private async Task<string?> AccessAsync(int site, SiteIntegration target, string? rejected, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            if (await Rows(site).AsNoTracking().FirstOrDefaultAsync(ct) is not { } row) return null;
            var secret = Unprotect(row, site, target);
            if (row.Key == TokenKey) return secret;
            var grant = JsonSerializer.Deserialize<GoogleGrant>(secret)!;
            if (grant.Usable(rejected)) return grant.AccessToken;
            grant = await RequestAsync(GoogleTokens.Refresh(grant), ct);
            await SaveAsync(GrantKey, site, target, JsonSerializer.Serialize(grant), null, ct);
            return grant.AccessToken;
        }
        finally { Gate.Release(); }
    }

    private async Task<HttpResponseMessage> SendAsync(string location, string token, CancellationToken ct)
    {
        using var http = factory.CreateClient(nameof(BusinessProfileClient));
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://mybusinessbusinessinformation.googleapis.com/v1/" + location +
            "?readMask=name,title,phoneNumbers,storefrontAddress,websiteUri");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request, ct);
    }

    public async Task<(string Name, string Phone, string Address)?> GetProfileAsync(string siteUrl, CancellationToken ct)
    {
        if (!options.Value.Integrations.GoogleBusinessProfile.Enabled ||
            resources.Value.Match(siteUrl) is not { } match || !Valid(match.Value)) return null;
        try
        {
            if (await AccessAsync(match.Key, match.Value, null, ct) is not { } token) return null;
            var response = await SendAsync(match.Value.BusinessLocation, token, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized &&
                await AccessAsync(match.Key, match.Value, token, ct) is { } renewed && renewed != token)
            {
                response.Dispose();
                response = await SendAsync(match.Value.BusinessLocation, renewed, ct);
            }
            using var answer = response;
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent) return null;
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (data.GetProperty("name").GetString() != match.Value.BusinessLocation ||
                data.TryGetProperty("websiteUri", out var website) &&
                (!Uri.TryCreate(website.GetString(), UriKind.Absolute, out var uri) ||
                 !uri.IdnHost.Equals(match.Value.Domain, StringComparison.OrdinalIgnoreCase)))
                throw new JsonException();
            var name = data.GetProperty("title").GetString();
            var phone = data.GetProperty("phoneNumbers").GetProperty("primaryPhone").GetString();
            var postal = data.GetProperty("storefrontAddress");
            var parts = postal.GetProperty("addressLines").EnumerateArray().Select(v => v.GetString()).ToList();
            foreach (var field in new[] { "locality", "administrativeArea", "postalCode", "regionCode" })
                if (postal.TryGetProperty(field, out var value)) parts.Add(value.GetString());
            var address = string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
            return string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(phone) || address.Length == 0
                ? null : (name, phone, address);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex) { throw new HttpRequestException("Business Profile request failed.", null, ex.StatusCode); }
        catch (Exception) { throw new HttpRequestException("Business Profile unavailable or invalid response."); }
    }
}
