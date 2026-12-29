using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Writes the first exception of each check in a run to the server log. A check can fail on every page.</summary>
internal sealed class CheckErrorLog(ILogger? logger, Guid runId)
{
    private readonly ConcurrentDictionary<string, byte> seen = new(StringComparer.OrdinalIgnoreCase);

    internal void Report(string checkId, string? url, Exception? error)
    {
        if (error is null || !seen.TryAdd(checkId, 0)) return;
        logger?.LogWarning(error, "Audit {RunId}: check {CheckId} failed at {Url}. Later failures of this check in the run are not logged",
            runId, checkId, url);
    }
}
