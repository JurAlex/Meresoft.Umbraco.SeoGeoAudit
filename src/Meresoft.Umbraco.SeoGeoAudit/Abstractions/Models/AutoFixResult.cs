namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Outcome of applying or rolling back an automatic fix.</summary>
public sealed class AutoFixResult
{
    /// <summary>Whether the operation succeeded.</summary>
    public bool Success { get; init; }

    /// <summary>Identifier of the associated fix log entry.</summary>
    public Guid? FixLogId { get; init; }

    /// <summary>Explanation of a failure.</summary>
    public string? Message { get; init; }

    /// <summary>Optional machine-readable error code.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Creates a successful outcome linked to a fix log entry.</summary>
    public static AutoFixResult Ok(Guid fixLogId) =>
        new() { Success = true, FixLogId = fixLogId };

    /// <summary>Creates a failed outcome with a message and optional error code.</summary>
    public static AutoFixResult Fail(string message, string? errorCode = null) =>
        new() { Success = false, Message = message, ErrorCode = errorCode };
}
