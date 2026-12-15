using Microsoft.Extensions.Logging;

namespace MiddlewarePipeline.Api.Tests;

/// <summary>Envía las entradas de este proyecto a un <see cref="LogCollector"/>, dejando fuera las del framework.</summary>
internal sealed class CollectingLogger(LogCollector collector, string category) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => collector.Scopes.Push(state);

    public bool IsEnabled(LogLevel logLevel) => category.StartsWith("MiddlewarePipeline.Api", StringComparison.Ordinal);

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var scopes = new List<string>();
        collector.Scopes.ForEachScope((scope, list) => list.Add(scope?.ToString() ?? ""), scopes);

        collector.Add(new LogEntry(logLevel, formatter(state, exception), string.Join(" => ", scopes), exception));
    }
}
