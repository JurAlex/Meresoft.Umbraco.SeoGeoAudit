using System.Collections.Concurrent;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal sealed class AuditProgress(int owner, CancellationToken stopping) : IDisposable
{
    internal int Owner => owner;
    internal readonly CancellationTokenSource Stop = CancellationTokenSource.CreateLinkedTokenSource(stopping);
    internal int Planned;
    internal int Processed;
    public void Dispose() => Stop.Dispose();
}

internal sealed class ActiveAudits : ConcurrentDictionary<Guid, AuditProgress>;
