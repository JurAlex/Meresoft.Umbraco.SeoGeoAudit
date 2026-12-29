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
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.BusinessProfile;

/// <summary>Reads the configured Google location using a protected, site-specific access token.</summary>
public sealed class BusinessProfileClient(AuditDbContext db, IDataProtectionProvider protection,
    IHttpClientFactory factory, IOptions<ExternalServicesOptions> resources, IOptions<SeoGeoAuditOptions> options)
    : IGeoBusinessProfile
{
    private const string Key = "BusinessProfile.Access.v1";

    private IDataProtector Protector(int site, SiteIntegration target) =>
        protection.CreateProtector(Key, site.ToString(), target.Domain, target.BusinessLocation);

    private Task<AuditSetting?> GrantAsync(int site, CancellationToken ct) =>
        db.AuditSettings.SingleOrDefaultAsync(s => s.Key == Key && s.SiteId == site && s.Culture == null, ct);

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
        var row = await GrantAsync(site, ct);
        if (row == null)
        {
            row = new AuditSetting { Id = Guid.NewGuid(), Key = Key, SiteId = site, ValueJson = "" };
            db.Add(row);
        }
        row.ValueJson = JsonSerializer.Serialize(Protector(site, target).Protect(token));
        row.UpdatedAtUtc = DateTime.UtcNow;
        row.UpdatedByUserId = user;
        await db.SaveChangesAsync(ct);
    }

    public async Task<(string Name, string Phone, string Address)?> GetProfileAsync(string siteUrl, CancellationToken ct)
    {
        if (!options.Value.Integrations.GoogleBusinessProfile.Enabled ||
            resources.Value.Match(siteUrl) is not { } match || !Valid(match.Value) ||
            await GrantAsync(match.Key, ct) is not { } row) return null;
        try
        {
            var token = Protector(match.Key, match.Value).Unprotect(JsonSerializer.Deserialize<string>(row.ValueJson)!);
            using var http = factory.CreateClient(nameof(BusinessProfileClient));
            var url = "https://mybusinessbusinessinformation.googleapis.com/v1/" + match.Value.BusinessLocation +
                "?readMask=name,title,phoneNumbers,storefrontAddress,websiteUri";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request, ct);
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
