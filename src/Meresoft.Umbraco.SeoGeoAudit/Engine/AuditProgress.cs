using System.Collections.Concurrent;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal sealed class AuditProgress(int owner, CancellationToken stopping) : IDisposable
{
    internal int Owner => owner;
    internal readonly CancellationTokenSource Stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);
    internal int Planned;
    internal int Processed;

    /// <summary>Site of a page audit. Null for other runs.</summary>
    internal int? PageSite { get; init; }

    /// <summary>Checks of a page audit. Pages are counted separately above.</summary>
    internal int PlannedChecks;
    internal int ProcessedChecks;

    /// <summary>Completes after the run has released its site.</summary>
    internal readonly TaskCompletionSource Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Dispose() => Stop.Dispose();
}

internal sealed class ActiveAudits : ConcurrentDictionary<Guid, AuditProgress>;
