using System.Text.Json;
using AngleSharp.Html.Dom;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

public static partial class ContentHelpers
{
    private static List<JsonElement> JsonNodes(IHtmlDocument document)
    {
        var nodes = new List<JsonElement>();
        void Visit(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in value.EnumerateArray())
                    Visit(item);
            }
            else if (value.ValueKind == JsonValueKind.Object)
            {
                nodes.Add(value);
                foreach (var property in value.EnumerateObject())
                    Visit(property.Value);
            }
        }

        foreach (var script in document.QuerySelectorAll("script[type='application/ld+json' i]"))
        {
            try
            {
                Visit(JsonSerializer.Deserialize<JsonElement>(script.TextContent));
            }
            catch (JsonException)
            {
                // A malformed block does not invalidate other JSON-LD scripts.
            }
        }
        return nodes;
    }

    private static string? Field(JsonElement node, string key) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static IEnumerable<JsonElement> Values(JsonElement node, string key)
    {
        if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(key, out var value))
            yield break;
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                yield return item;
        }
        else
            yield return value;
    }

    private static bool HasType(JsonElement node, string type) =>
        Values(node, "@type").Any(t => t.ValueKind == JsonValueKind.String &&
            t.GetString()?.Split('/', ':').Last() == type);

    private static IEnumerable<JsonElement> Authors(List<JsonElement> nodes, bool articlesOnly)
    {
        foreach (var node in nodes)
        {
            if (articlesOnly && !HasType(node, "Article") && !HasType(node, "NewsArticle")
                && !HasType(node, "BlogPosting"))
                continue;

            foreach (var author in Values(node, "author"))
            {
                yield return author;
                if (Field(author, "@id") is { } id)
                {
                    foreach (var linked in nodes.Where(n => Field(n, "@id") == id))
                        yield return linked;
                }
            }
        }
    }

    internal static bool HasArticleAuthor(IHtmlDocument document) =>
        Authors(JsonNodes(document), true).Any(a => HasType(a, "Person") || HasType(a, "Organization"));

    internal static bool HasFaqSchema(IHtmlDocument document) =>
        JsonNodes(document).Any(n => HasType(n, "FAQPage"));
}
