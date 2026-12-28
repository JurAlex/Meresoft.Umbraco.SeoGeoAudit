using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Compares a Google Business Profile with LocalBusiness name, phone and address.</summary>
public sealed class NapGbpCheck : AuditCheckBase
{
    public override string Id => "geo.nap.gbp";
    public override string Title => "Business profile consistency";
    public override AuditCategory Category => AuditCategory.Geo;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Compares a Google Business Profile with LocalBusiness name, phone and address";
    public override string Recommendation => "Align the business profile and structured contact details";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        if (!GeoHelpers.Integrations(ctx).GoogleBusinessProfile.Enabled)
            return CheckResult.Skip("Google Business Profile is disabled");

        var business = (await SchemaExtractor.NodesAsync(ctx, ct))
            .FirstOrDefault(n => n.Type.Equals("LocalBusiness", StringComparison.OrdinalIgnoreCase));
        if (business is null)
            return CheckResult.Skip("No LocalBusiness schema");
        if (ctx.Page is { } page && ctx.Services.GetService<Microsoft.Extensions.Options.IOptions<Configuration.ExternalServicesOptions>>()
            ?.Value.Match(ctx.SiteDomain) is { } mapping && await SiteDiscovery.ForPageAsync(ctx.Services, page, ct) != mapping.Key)
            return CheckResult.Skip("Business profile belongs to a different site");
        if (ctx.Services.GetService<IGeoBusinessProfile>() is not { } client ||
            await client.GetProfileAsync(ctx.SiteDomain, ct) is not { } profile)
            return CheckResult.Skip("Business profile unavailable");

        var json = business.Json;
        var differences = new List<string>();
        if (Normalize(Field(json, "name")) != Normalize(profile.Name))
            differences.Add("name");
        if (Digits(Field(json, "telephone")) != Digits(profile.Phone))
            differences.Add("phone");

        var address = Field(json, "address");
        if (json.TryGetProperty("address", out var postal) && postal.ValueKind == JsonValueKind.Object)
        {
            string[] fields = ["streetAddress", "addressLocality", "addressRegion", "postalCode", "addressCountry"];
            address = string.Join(" ", fields.Select(field => Field(postal, field)));
        }
        if (Normalize(address) != Normalize(profile.Address))
            differences.Add("address");

        var result = differences.Count == 0 ? CheckResult.Pass() : CheckResult.Fail("GBP profile mismatch with LocalBusiness schema: {0}", string.Join(", ", differences));

        return Data.IntegrationEvidence.Attach(ctx, Id, result, new
        {
            site = new { name = Field(json, "name"), phone = Field(json, "telephone"), address },
            profile = new { profile.Name, profile.Phone, profile.Address }, differences
        });

        static string Field(JsonElement obj, string key) =>
            obj.TryGetProperty(key, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number
                ? value.ToString() : string.Empty;

        static string Normalize(string value) => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        static string Digits(string value) => new(value.Where(char.IsDigit).ToArray());
    }
}
