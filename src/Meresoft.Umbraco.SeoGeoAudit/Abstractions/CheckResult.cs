namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Outcome returned by an individual check.</summary>
public sealed class CheckResult
{
    public AuditStatus Status { get; init; }
    public string? Message { get; init; }
    public string? DetailsJson { get; init; }
    public long DurationMs { get; set; }

    /// <summary>Cause of an execution error, for the server log only.</summary>
    internal Exception? Exception { get; init; }

    /// <summary>Creates a passing result.</summary>
    public static CheckResult Pass() => new() { Status = AuditStatus.Passed };

    /// <summary>Creates a failure with an optional composite format string.</summary>
    public static CheckResult Fail(string template, params object[] args) =>
        new() { Status = AuditStatus.Failed, Message = args.Length == 0 ? template : string.Format(template, args) };

    /// <summary>Records why a check was skipped.</summary>
    public static CheckResult Skip(string reason) => new() { Status = AuditStatus.Skipped, Message = reason };

    /// <summary>Records why the check does not apply. Unlike a skip, this does not reduce coverage.</summary>
    public static CheckResult NotApplicable(string reason) => new() { Status = AuditStatus.NotApplicable, Message = reason };

    /// <summary>Records a check execution error.</summary>
    public static CheckResult Error(string message) => new() { Status = AuditStatus.Error, Message = message };

    /// <summary>Records an exception. The message carries only its type name.</summary>
    internal static CheckResult Error(Exception error) =>
        new() { Status = AuditStatus.Error, Message = error.GetType().Name, Exception = error };
}
