using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;

/// <summary>Keeps each entry the way a server log would render it, including the exception.</summary>
public sealed class CapturingLogger<T> : ILogger<T>
{
    public ConcurrentQueue<string> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;

    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format) =>
        Entries.Enqueue($"{level}: {format(state, ex)} {ex}");
}
