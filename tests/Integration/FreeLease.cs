using Meresoft.Umbraco.SeoGeoAudit.Data;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>A lease that no other server competes for.</summary>
internal sealed class FreeLease : ILeaseStore
{
    public Task<bool> AcquireAsync(Guid owner, DateTime occurrence, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> RenewAsync(Guid owner, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> ReleaseAsync(Guid owner, CancellationToken ct) => Task.FromResult(true);
}
