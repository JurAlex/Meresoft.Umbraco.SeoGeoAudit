namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Applies and rolls back automatic fixes.</summary>
public interface IAutoFix
{
    Task<AutoFixResult> ApplyAsync(AuditRunCheckResult result, int userId, CancellationToken ct);
    Task<AutoFixResult> RollbackAsync(Guid fixLogId, int userId, CancellationToken ct);
}
