namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Outcome returned by an individual check.</summary>
public sealed class CheckResult
{
    public AuditStatus Status { get; init; }
    public string? Message { get; init; }
    public string? DetailsJson { get; init; }
    public long DurationMs { get; set; }

    /// <summary>Creates a passing result.</summary>
    public static CheckResult Pass() => new() { Status = AuditStatus.Passed };

    /// <summary>Creates a failure with an optional composite format string.</summary>
    public static CheckResult Fail(string template, params object[] args) =>
        new() { Status = AuditStatus.Failed, Message = args.Length == 0 ? template : string.Format(template, args) };

    /// <summary>Records why a check was skipped.</summary>
    public static CheckResult Skip(string reason) => new() { Status = AuditStatus.Skipped, Message = reason };

    /// <summary>Records a check execution error.</summary>
    public static CheckResult Error(string message) => new() { Status = AuditStatus.Error, Message = message };
}
