using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Indexes checks by case-insensitive ID and preserves registration order.</summary>
public sealed class AuditCheckRegistry : IAuditCheckRegistry
{
    private readonly IReadOnlyList<IAuditCheck> _checks;
    private readonly Dictionary<string, IAuditCheck> _byId = new(StringComparer.OrdinalIgnoreCase);

    public AuditCheckRegistry(IEnumerable<IAuditCheck> checks)
    {
        var ordered = new List<IAuditCheck>();
        foreach (var check in checks)
        {
            if (!_byId.TryAdd(check.Id, check))
                throw new InvalidOperationException($"Duplicate audit check ID '{check.Id}'.");

            ordered.Add(check);
        }

        _checks = ordered.AsReadOnly();
    }

    public IReadOnlyList<IAuditCheck> GetAll() => _checks;

    public IAuditCheck? GetById(string id) => _byId.GetValueOrDefault(id);
}
