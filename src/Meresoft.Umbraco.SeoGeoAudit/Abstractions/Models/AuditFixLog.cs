namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Document changes recorded for an automatic fix and its rollback.</summary>
public sealed class AuditFixLog
{
    /// <summary>Fix log identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Result that prompted the fix.</summary>
    public Guid CheckResultId { get; set; }

    /// <summary>Registered check identifier.</summary>
    public required string CheckId { get; set; }

    /// <summary>Modified Umbraco document identifier.</summary>
    public int DocumentId { get; set; }

    /// <summary>Modified culture.</summary>
    public required string Culture { get; set; }

    /// <summary>State before the fix in JSON format.</summary>
    public required string BeforeJson { get; set; }

    /// <summary>State after the fix in JSON format.</summary>
    public required string AfterJson { get; set; }

    /// <summary>Identifier of the user who applied the fix.</summary>
    public int AppliedByUserId { get; set; }

    /// <summary>UTC time when the fix was applied.</summary>
    public DateTime AppliedAtUtc { get; set; }

    /// <summary>Whether the fix has been reverted.</summary>
    public bool IsRolledBack { get; set; }

    /// <summary>UTC time of rollback, if performed.</summary>
    public DateTime? RolledBackAtUtc { get; set; }

    /// <summary>Identifier of the user who reverted the fix, if applicable.</summary>
    public int? RolledBackByUserId { get; set; }
}
