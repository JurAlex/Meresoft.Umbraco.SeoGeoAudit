namespace Meresoft.Umbraco.SeoGeoAudit.Configuration;

/// <summary>SEO field aliases by document type and culture.</summary>
public sealed class PropertyMappingOptions
{
    public Dictionary<string, Dictionary<string, PropertyAliases>> Types { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal ResolvedAliases Resolve(string type, string culture)
    {
        PropertyAliases? aliases = null;
        if (Types.TryGetValue(type, out var variants))
            aliases = variants.FirstOrDefault(p => p.Key.Equals(culture, StringComparison.OrdinalIgnoreCase)).Value
                ?? variants.GetValueOrDefault("*");
        return new ResolvedAliases
        {
            Title = aliases?.Title ?? ["metaTitle", "seoTitle", "pageTitle"],
            Description = aliases?.Description ?? ["metaDescription", "seoDescription"],
            Heading = aliases?.Heading ?? ["heading", "pageHeading"],
            Body = aliases?.Body ?? ["bodyText", "mainContent", "content"],
        };
    }
}

/// <summary>Ordered aliases. An empty array disables matching that field.</summary>
public sealed class PropertyAliases
{
    public string[]? Title { get; set; }
    public string[]? Description { get; set; }

    /// <summary>Fields rendered as the main heading.</summary>
    public string[]? Heading { get; set; }

    /// <summary>Text and rich text fields rendered as page content.</summary>
    public string[]? Body { get; set; }
}

internal sealed class ResolvedAliases
{
    internal required string[] Title { get; init; }
    internal required string[] Description { get; init; }
    internal required string[] Heading { get; init; }
    internal required string[] Body { get; init; }
}
