using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Elements of one page or site that break the same rule. They are stored as one finding.</summary>
internal sealed class Violations
{
    /// <summary>Most elements stored for one finding. Checks that send requests also stop here.</summary>
    internal const int Limit = 50;
    private const int MaxTarget = 500, MaxNote = 200;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal sealed record Item(string Target, string? Note);
    internal sealed record List(int Total, bool Complete, IReadOnlyList<Item> Items);
    private sealed record Details(List? Violations);

    private readonly HashSet<Item> seen = [];
    private readonly List<Item> items = [];
    internal string? IncompleteReason { get; set; }
    private string? message;

    internal bool Full => seen.Count >= Limit;

    /// <summary>Adds an element unless it is already listed. The message of the first one describes the finding.</summary>
    internal void Add(string target, string? note, string template, params object[] args)
    {
        var item = new Item(Cut(target, MaxTarget), note == null ? null : Cut(note, MaxNote));
        if (!seen.Add(item)) return;
        message ??= CheckResult.Fail(template, args).Message;
        if (items.Count < Limit) items.Add(item);
    }

    /// <summary>Runs a scan. A violation that was already found survives a later failure or timeout.</summary>
    internal static async Task<CheckResult> CollectAsync(Func<Violations, Task> scan, bool stopsAtLimit = false)
    {
        var found = new Violations();
        try
        {
            await scan(found);
        }
        catch (Exception ex) when (found.seen.Count > 0)
        {
            return found.Result(false, " (the rest could not be checked)", ex is OperationCanceledException ? null : ex);
        }
        return found.IncompleteReason is { } reason
            ? found.Result(false, $" ({reason})")
            : found.Result(!stopsAtLimit || !found.Full);
    }

    private CheckResult Result(bool complete, string? suffix = null, Exception? error = null)
    {
        if (seen.Count == 0) return CheckResult.Pass();
        if (seen.Count > 1) suffix = $" (and {(complete ? "" : "at least ")}{seen.Count - 1} more)" + suffix;
        return new CheckResult
        {
            Status = AuditStatus.Failed, Message = message + suffix, Exception = error,
            DetailsJson = JsonSerializer.Serialize(new Details(new List(seen.Count, complete, items)), Json)
        };
    }

    /// <summary>Reads the stored elements. Findings of earlier versions and other checks have none.</summary>
    internal static List? Read(string? details)
    {
        if (details?.StartsWith("{\"violations\":", StringComparison.Ordinal) != true) return null;
        try { return JsonSerializer.Deserialize<Details>(details, Json)?.Violations; }
        catch (JsonException) { return null; }
    }

    private static string Cut(string value, int length) =>
        value.Length <= length ? value : value[..(char.IsHighSurrogate(value[length - 2]) ? length - 2 : length - 1)] + "…";
}
