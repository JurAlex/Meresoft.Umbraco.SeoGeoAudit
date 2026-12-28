using System.Security.Cryptography;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

internal static class IntegrationEvidence
{
    private static IDataProtector Protector(IDataProtectionProvider provider, string id, Uri url) =>
        provider.CreateProtector("Meresoft.SeoGeoAudit.Analytics.v1", id, url.IdnHost);

    internal static CheckResult Attach(AuditContext ctx, string id, CheckResult result, object data)
    {
        if (ctx.Services.GetService<IDataProtectionProvider>() is not { } keys ||
            !Uri.TryCreate(ctx.Url, UriKind.Absolute, out var url)) return result;
        var payload = JsonSerializer.Serialize(data, JsonSerializerOptions.Web);
        return new CheckResult
        {
            Status = result.Status, Message = result.Message,
            DetailsJson = JsonSerializer.Serialize(Protector(keys, id, url).Protect(payload))
        };
    }

    internal static JsonElement? Read(IDataProtectionProvider keys, string id, string? page, string? details)
    {
        if (details == null || !Uri.TryCreate(page, UriKind.Absolute, out var url)) return null;
        try
        {
            var encrypted = JsonSerializer.Deserialize<string>(details);
            return encrypted == null ? null : JsonSerializer.Deserialize<JsonElement>(Protector(keys, id, url).Unprotect(encrypted));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }
}
