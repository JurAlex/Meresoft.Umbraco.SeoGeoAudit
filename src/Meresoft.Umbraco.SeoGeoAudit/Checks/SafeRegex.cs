using System.Text.RegularExpressions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks;

/// <summary>
/// Regular expressions for downloaded and editor-supplied content. The check timeout cannot interrupt a match,
/// so each search has its own limit. Exceeding it throws, which records the check as an error.
/// </summary>
internal static class SafeRegex
{
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    internal static bool IsMatch(string text, string pattern, RegexOptions options = RegexOptions.None) =>
        Regex.IsMatch(text, pattern, options, Timeout);

    internal static Match Match(string text, string pattern, RegexOptions options = RegexOptions.None) =>
        Regex.Match(text, pattern, options, Timeout);

    /// <summary>Matches are found lazily. The limit applies to the search for each one.</summary>
    internal static MatchCollection Matches(string text, string pattern, RegexOptions options = RegexOptions.None) =>
        Regex.Matches(text, pattern, options, Timeout);

    internal static int Count(string text, string pattern, RegexOptions options = RegexOptions.None) =>
        Regex.Count(text, pattern, options, Timeout);

    internal static string Replace(string text, string pattern, string replacement, RegexOptions options = RegexOptions.None) =>
        Regex.Replace(text, pattern, replacement, options, Timeout);
}
