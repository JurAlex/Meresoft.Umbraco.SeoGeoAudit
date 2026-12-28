namespace Meresoft.Umbraco.SeoGeoAudit.Security;

internal sealed class SiteBusyException() : InvalidOperationException("Site audit already running.");

internal sealed class SiteRunGate
{
    private readonly HashSet<int?> active = [];

    internal IDisposable Enter(int? site)
    {
        lock (active)
        {
            if (active.Contains(null) || site is null && active.Count > 0 || !active.Add(site))
                throw new SiteBusyException();
            return new Lease(this, site);
        }
    }

    private sealed class Lease(SiteRunGate gate, int? site) : IDisposable
    {
        private bool released;
        public void Dispose()
        {
            lock (gate.active)
            {
                if (!released) gate.active.Remove(site);
                released = true;
            }
        }
    }
}
