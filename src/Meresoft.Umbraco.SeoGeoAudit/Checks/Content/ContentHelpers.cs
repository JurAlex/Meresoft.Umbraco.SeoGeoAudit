using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Extracts readable content and publication metadata from HTML.</summary>
public static partial class ContentHelpers
{
    internal static IElement Main(IHtmlDocument document) =>
        document.QuerySelector("main") ?? document.QuerySelector("article") ?? document.Body!;

    internal static string[] Words(string text) =>
        SafeRegex.Matches(text, @"[\p{L}\p{N}]+").Select(match => match.Value).ToArray();

    /// <summary>Counts words of at least two characters outside navigation and auxiliary elements.</summary>
    public static int CountWords(string html) => Words(ExtractMainText(html)).Count(word => word.Length >= 2);

    /// <summary>Returns the text of the main region, article or page body.</summary>
    public static string ExtractMainText(string html)
    {
        using var document = TechnicalHelpers.ParseHtml(html);
        return ReadText(Main(document));
    }

    internal static string ReadText(IElement element, bool includeContactRegions = false)
    {
        var text = new StringBuilder();
        void Append(INode node)
        {
            if (node is IText value)
                text.Append(value.Data);
            if (node is not IElement e || e.LocalName is "script" or "style" ||
                (!includeContactRegions && e.LocalName is "nav" or "footer" or "aside"))
                return;

            var block = e.LocalName is "p" or "div" or "section" or "article" or "li" or "br" or "tr" or "td"
                or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "address" or "footer" or "aside" or "nav";
            if (block) text.AppendLine();
            foreach (var child in e.ChildNodes)
                Append(child);
            if (block) text.AppendLine();
        }

        Append(element);
        return text.ToString().Trim();
    }

    /// <summary>Hashes consecutive case-normalized word windows using SHA-256.</summary>
    public static HashSet<string> ComputeShingles(string text, int k = 5)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
        var words = Words(text.ToLowerInvariant());
        var hashes = new HashSet<string>();
        for (var i = 0; i <= words.Length - k; i++)
        {
            var window = string.Join(" ", words, i, k);
            hashes.Add(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(window))));
        }
        return hashes;
    }

    internal static bool IsQuestion(string text) =>
        text.TrimEnd().EndsWith('?') || SafeRegex.IsMatch(text,
            @"^\s*(how|what|why|when|where|who)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Reads author metadata, structured data or a visible author link.</summary>
    public static string? ExtractAuthor(IHtmlDocument document)
    {
        var meta = document.QuerySelector("meta[name='author' i]")?.GetAttribute("content")?.Trim();
        if (!string.IsNullOrEmpty(meta))
            return meta;

        var nodes = JsonNodes(document);
        foreach (var author in Authors(nodes, false))
        {
            var name = author.ValueKind == System.Text.Json.JsonValueKind.String
                ? author.GetString() : Field(author, "name");
            if (!string.IsNullOrWhiteSpace(name))
                return name.Trim();
        }
        return document.QuerySelector("a[rel~='author' i]")?.TextContent.Trim();
    }

    /// <summary>Reads UTC publication and modification dates in metadata priority order.</summary>
    public static (DateTime? pub, DateTime? upd) ExtractDates(IHtmlDocument document)
    {
        static DateTime? Parse(string? value) =>
            DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) ? date : null;

        DateTime? pub = null, upd = null;
        foreach (var meta in document.QuerySelectorAll("meta[content]"))
        {
            var key = meta.GetAttribute("property") ?? meta.GetAttribute("name");
            if (key?.ToLowerInvariant() == "article:published_time")
                pub ??= Parse(meta.GetAttribute("content"));
            if (key?.ToLowerInvariant() == "article:modified_time")
                upd ??= Parse(meta.GetAttribute("content"));
        }
        foreach (var node in JsonNodes(document))
        {
            pub ??= Parse(Field(node, "datePublished"));
            upd ??= Parse(Field(node, "dateModified"));
        }
        var unlabelled = new List<DateTime>();
        foreach (var time in document.QuerySelectorAll("time[datetime]"))
        {
            if (Parse(time.GetAttribute("datetime")) is not { } date)
                continue;
            var label = $"{time.GetAttribute("itemprop")} {time.ClassName}";
            if (SafeRegex.IsMatch(label, "modified|updated", RegexOptions.IgnoreCase))
                upd ??= date;
            else if (label.Contains("published", StringComparison.OrdinalIgnoreCase) || time.HasAttribute("pubdate"))
                pub ??= date;
            else
                unlabelled.Add(date);
        }
        if (unlabelled.Count > 0) pub ??= unlabelled[0];
        if (unlabelled.Count > 1) upd ??= unlabelled[1];
        return (pub, upd);
    }

    /// <summary>Collects distinct normalized phone numbers, street addresses and business names.</summary>
    public static (HashSet<string> phones, HashSet<string> addresses, HashSet<string> names)
        DetectNapMentions(string text)
    {
        var phones = new HashSet<string>();
        foreach (Match match in SafeRegex.Matches(text, @"(?<!\d)\+?\(?\d(?:[ ().-]*\d){9,14}(?!\d)"))
        {
            var digits = SafeRegex.Replace(match.Value, @"\D", "");
            phones.Add(digits.Length == 11 && digits[0] == '8' ? "7" + digits[1..] : digits);
        }

        HashSet<string> Mentions(string pattern) =>
            SafeRegex.Matches(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                .Select(m => SafeRegex.Replace(m.Value.Trim(), @"\s+", " "))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addresses = Mentions(
            @"\b\d+[a-z]?[ \t]+(?:[\p{L}.-]+[ \t]+){1,6}(?:street|st|avenue|ave|road|rd|lane|ln|boulevard|blvd|drive|dr)\b" +
            @"|\baddress[ \t]*:[ \t]*[^\r\n;|]{1,100}");
        var names = Mentions(@"\b(?:LLC|company:|name:)[ \t]+[^\r\n;|,]{1,80}");
        return (phones, addresses, names);
    }
}
