using System.Diagnostics;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Measures check duration and converts execution failures to error results.</summary>
public abstract class AuditCheckBase : IAuditCheck
{
    public abstract string Id { get; }
    public abstract string Title { get; }
    public abstract AuditCategory Category { get; }
    public abstract AuditSeverity Severity { get; }
    public abstract AuditApplicability AppliesTo { get; }
    public abstract string Description { get; }
    public abstract string Recommendation { get; }
    public abstract bool AutoFixable { get; }

    public virtual Task<AutoFixResult> ApplyFixAsync(AuditContext ctx, CancellationToken ct) =>
        throw new NotSupportedException($"Check '{Id}' does not support automatic fixes.");

    public async Task<CheckResult> ExecuteAsync(AuditContext ctx, CancellationToken ct)
    {
        var timer = Stopwatch.StartNew();
        CheckResult result;
        try
        {
            result = await ExecuteCoreAsync(ctx, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            result = CheckResult.Error(ex.GetType().Name);
        }

        result.DurationMs = timer.ElapsedMilliseconds;
        return result;
    }

    protected abstract Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct);
}
