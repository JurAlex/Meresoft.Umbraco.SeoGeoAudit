namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Persisted audit setting with optional site and culture scope.</summary>
public sealed class AuditSetting
{
    /// <summary>Setting identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Optional site scope.</summary>
    public int? SiteId { get; set; }

    /// <summary>Optional culture scope.</summary>
    public string? Culture { get; set; }

    /// <summary>Setting key.</summary>
    public required string Key { get; set; }

    /// <summary>Setting value in JSON format.</summary>
    public required string ValueJson { get; set; }

    /// <summary>UTC time of the last update.</summary>
    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Identifier of the user who last updated the setting.</summary>
    public int UpdatedByUserId { get; set; }
}
