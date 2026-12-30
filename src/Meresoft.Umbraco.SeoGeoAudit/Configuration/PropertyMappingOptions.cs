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
            Alt = aliases?.Alt ?? [],
            Links = aliases?.Links ?? [],
            Headings = aliases?.Headings ?? [],
            Text = aliases?.Text ?? [],
            Author = aliases?.Author ?? [],
            PublishedDate = aliases?.PublishedDate ?? [],
            UpdatedDate = aliases?.UpdatedDate ?? [],
            OpenGraph = aliases?.OpenGraph ?? [],
            Contacts = aliases?.Contacts ?? [],
            Schema = aliases?.Schema ?? [],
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
    internal static bool Compatible(string field, string editor) => editor switch
    {
        "Umbraco.TextBox" or "Umbraco.TextArea" => true,
        "Umbraco.RichText" => field is nameof(Body) or nameof(Text) or nameof(Alt) or nameof(Links) or nameof(Headings) or nameof(Contacts),
        "Umbraco.DateTime" or "Umbraco.DateTimePicker" => field is nameof(PublishedDate) or nameof(UpdatedDate),
        "Umbraco.MultiUrlPicker" => field is nameof(Links) or nameof(Contacts),
        "Umbraco.MediaPicker3" => field == nameof(OpenGraph),
        _ => false
    };

    /// <summary>Confirmed Alt field aliases.</summary>
    public string[]? Alt { get; set; }
    /// <summary>Confirmed Links field aliases.</summary>
    public string[]? Links { get; set; }
    /// <summary>Confirmed Headings field aliases.</summary>
    public string[]? Headings { get; set; }
    /// <summary>Confirmed Text field aliases.</summary>
    public string[]? Text { get; set; }
    /// <summary>Confirmed Author field aliases.</summary>
    public string[]? Author { get; set; }
    /// <summary>Confirmed PublishedDate field aliases.</summary>
    public string[]? PublishedDate { get; set; }
    /// <summary>Confirmed UpdatedDate field aliases.</summary>
    public string[]? UpdatedDate { get; set; }
    /// <summary>Confirmed OpenGraph field aliases.</summary>
    public string[]? OpenGraph { get; set; }
    /// <summary>Confirmed Contacts field aliases.</summary>
    public string[]? Contacts { get; set; }
    /// <summary>Confirmed Schema field aliases.</summary>
    public string[]? Schema { get; set; }
    public string[]? Title { get; set; }
    public string[]? Description { get; set; }

    /// <summary>Fields rendered as the main heading.</summary>
    public string[]? Heading { get; set; }

    /// <summary>Text and rich text fields rendered as page content.</summary>
    public string[]? Body { get; set; }
}

internal sealed class ResolvedAliases
{
    internal string[] Alt { get; init; } = [];
    internal string[] Links { get; init; } = [];
    internal string[] Headings { get; init; } = [];
    internal string[] Text { get; init; } = [];
    internal string[] Author { get; init; } = [];
    internal string[] PublishedDate { get; init; } = [];
    internal string[] UpdatedDate { get; init; } = [];
    internal string[] OpenGraph { get; init; } = [];
    internal string[] Contacts { get; init; } = [];
    internal string[] Schema { get; init; } = [];
    internal required string[] Title { get; init; }
    internal required string[] Description { get; init; }
    internal required string[] Heading { get; init; }
    internal required string[] Body { get; init; }
}
