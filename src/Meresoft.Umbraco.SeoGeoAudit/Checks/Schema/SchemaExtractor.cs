using System.Text.Json;
using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>A JSON-LD script with its parsed value or syntax error.</summary>
public sealed record JsonLdBlock(string Raw, JsonElement? Parsed, string? ParseError);

/// <summary>A structured data object and one of its declared types.</summary>
public sealed record SchemaNode(JsonElement Json, string Type);

/// <summary>Extracts structured data from HTML without fetching remote contexts.</summary>
public static class SchemaExtractor
{
    /// <summary>Reads all JSON-LD scripts, retaining malformed blocks for diagnostics.</summary>
    public static async Task<IReadOnlyList<JsonLdBlock>> ExtractAsync(AuditContext ctx, CancellationToken ct)
    {
        using var document = TechnicalHelpers.ParseHtml(await TechnicalHelpers.FetchHtmlAsync(ctx, ct));
        return Extract(document, ct);
    }

    internal static IReadOnlyList<JsonLdBlock> Extract(IHtmlDocument document, CancellationToken ct)
    {
        var blocks = new List<JsonLdBlock>();
        foreach (var script in document.QuerySelectorAll("script[type]"))
        {
            ct.ThrowIfCancellationRequested();
            var mime = script.GetAttribute("type")!.Split(';', 2)[0].Trim();
            if (!mime.Equals("Application/ld+json", StringComparison.OrdinalIgnoreCase))
                continue;

            var raw = script.TextContent;
            try
            {
                using var json = JsonDocument.Parse(raw);
                blocks.Add(new JsonLdBlock(raw, json.RootElement.Clone(), null));
            }
            catch (JsonException ex)
            {
                blocks.Add(new JsonLdBlock(raw, null, ex.Message));
            }
        }
        return blocks;
    }

    /// <summary>Enumerates typed nodes in objects, arrays, graphs and nested entities.</summary>
    public static IEnumerable<SchemaNode> Flatten(JsonLdBlock block) =>
        block.Parsed is { } root ? Visit(root) : [];

    private static IEnumerable<SchemaNode> Visit(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in value.EnumerateArray())
                foreach (var node in Visit(element))
                    yield return node;
        }
        if (value.ValueKind != JsonValueKind.Object)
            yield break;

        if (value.TryGetProperty("@type", out var type))
        {
            IEnumerable<JsonElement> types = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray() : [type];
            foreach (var item in types)
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } name)
                    yield return new SchemaNode(value, name.Split('/', ':').Last());
            }
        }

        foreach (var property in value.EnumerateObject())
        {
            if (property.Name is "@type" or "@context")
                continue;
            foreach (var node in Visit(property.Value))
                yield return node;
        }
    }

    /// <summary>Tests for any requested type without regard to case.</summary>
    public static bool HasType(IEnumerable<SchemaNode> nodes, params string[] types) =>
        nodes.Any(node => types.Contains(node.Type, StringComparer.OrdinalIgnoreCase));

    internal static async Task<IEnumerable<SchemaNode>> NodesAsync(AuditContext ctx, CancellationToken ct) =>
        (await ExtractAsync(ctx, ct)).SelectMany(Flatten);

    internal static bool MatchesAlias(AuditContext ctx, params string[] terms) =>
        terms.Any(term => ctx.Page?.ContentType?.Alias?.Contains(term, StringComparison.OrdinalIgnoreCase) == true);

    internal static IEnumerable<string> PropertyNames(AuditContext ctx) =>
        (ctx.Page?.ContentType?.PropertyTypes.Select(p => p.Alias) ?? [])
            .Concat(ctx.Page?.Properties.Select(p => p.Alias) ?? []);
}
