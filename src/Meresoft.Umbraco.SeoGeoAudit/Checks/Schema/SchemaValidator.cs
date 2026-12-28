using System.Text.Json;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Validates required and empty fields independently.</summary>
public static class SchemaValidator
{
    private static readonly Dictionary<string, string[]> RequiredFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Organization"] = ["name", "url"],
        ["WebSite"] = ["name", "url"],
        ["BreadcrumbList"] = ["itemListElement"],
        ["Article"] = ["headline", "author", "datePublished"],
        ["BlogPosting"] = ["headline", "author", "datePublished"],
        ["Product"] = ["name", "offers"],
        ["FAQPage"] = ["mainEntity"],
        ["LocalBusiness"] = ["name", "address", "telephone"],
        ["Review"] = ["author", "reviewRating"],
        ["AggregateRating"] = ["ratingValue", "reviewCount"]
    };

    /// <summary>Lists absent required properties for a known type.</summary>
    public static IReadOnlyList<string> ValidateRequired(SchemaNode node) =>
        RequiredFields.TryGetValue(node.Type, out var fields)
            ? fields.Where(field => !node.Json.TryGetProperty(field, out _)).ToArray()
            : [];

    /// <summary>Lists properties with null, blank or empty collection values.</summary>
    public static IReadOnlyList<string> ValidateEmpty(SchemaNode node) =>
        node.Json.EnumerateObject().Where(p => p.Value.ValueKind switch
        {
            JsonValueKind.Null => true,
            JsonValueKind.String => string.IsNullOrWhiteSpace(p.Value.GetString()),
            JsonValueKind.Array => p.Value.GetArrayLength() == 0,
            JsonValueKind.Object => !p.Value.EnumerateObject().Any(),
            _ => false
        }).Select(p => p.Name).ToArray();
}
