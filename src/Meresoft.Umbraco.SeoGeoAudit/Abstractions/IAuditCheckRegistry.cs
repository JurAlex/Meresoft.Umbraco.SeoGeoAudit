namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Provides access to registered checks.</summary>
public interface IAuditCheckRegistry
{
    IReadOnlyList<IAuditCheck> GetAll();
    IAuditCheck? GetById(string id);
}
