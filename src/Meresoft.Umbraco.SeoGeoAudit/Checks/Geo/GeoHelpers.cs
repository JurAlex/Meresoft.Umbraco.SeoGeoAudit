using System.Text.RegularExpressions;
using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>A Markdown heading and its link destinations in llms.txt.</summary>
public sealed record LlmsSection(string Heading, IReadOnlyList<string> Links);

/// <summary>Extracts GEO signals from HTML and crawler instructions.</summary>
public static partial class GeoHelpers
{
    /// <summary>Crawlers covered by the access check, in reporting order.</summary>
    public static IReadOnlyList<string> KnownAiCrawlers { get; } =
        Array.AsReadOnly<string>(["GPTBot", "ClaudeBot", "PerplexityBot", "Google-Extended", "CCBot", "Bytespider"]);

    /// <summary>Groups Markdown links under their nearest preceding heading.</summary>
    public static IReadOnlyList<LlmsSection> ParseLlmsTxt(string text, CancellationToken ct = default)
    {
        var sections = new List<LlmsSection>();
        List<string>? links = null;
        foreach (var line in text.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n'))
        {
            // The regex limit covers one search. The token bounds the whole file.
            ct.ThrowIfCancellationRequested();
            var heading = SafeRegex.Match(line, @"^\s*#{1,6}\s+(.+?)\s*$");
            if (heading.Success)
            {
                links = [];
                sections.Add(new LlmsSection(heading.Groups[1].Value, links));
                continue;
            }

            if (links is null)
                continue;

            foreach (Match match in SafeRegex.Matches(line, @"(?<!!)\[[^\]]*\]\(\s*<?([^\s)>]*)>?(?:\s+[^)]*)?\)"))
            {
                ct.ThrowIfCancellationRequested();
                links.Add(match.Groups[1].Value);
            }
        }
        return sections;
    }

    /// <summary>Finds question headings at levels two through four.</summary>
    public static IReadOnlyList<string> ExtractQuestions(IHtmlDocument document) =>
        document.QuerySelectorAll("h2,h3,h4").Select(h => h.TextContent.Trim())
            .Where(text => text.Contains('?') || ContentHelpers.IsQuestion(text)).ToArray();

    /// <summary>Detects summary containers or an aside.</summary>
    public static bool ExtractStructuredSummary(IHtmlDocument document) =>
        document.QuerySelector("section.summary, section.tldr, section.key-points, div.summary, div.tldr, div.key-points, aside") is not null;

    internal static bool MatchesHost(string host, string domain) =>
        host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);

    internal static string? BlockedCrawler(IEnumerable<string> lines)
    {
        var agents = new List<string>();
        var blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasRules = false;
        foreach (var line in lines)
        {
            var parts = line.Split('#', 2)[0].Split(':', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
                continue;

            if (parts[0].Equals("User-agent", StringComparison.OrdinalIgnoreCase))
            {
                if (hasRules)
                    agents.Clear();
                agents.Add(parts[1]);
                hasRules = false;
            }
            else
            {
                hasRules = true;
                if (parts[0].Equals("Disallow", StringComparison.OrdinalIgnoreCase) && parts[1] == "/")
                    blocked.UnionWith(agents);
            }
        }
        return KnownAiCrawlers.FirstOrDefault(bot => blocked.Contains("*") || blocked.Contains(bot));
    }
}
