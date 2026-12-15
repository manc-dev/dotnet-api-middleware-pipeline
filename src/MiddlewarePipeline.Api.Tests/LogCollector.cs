using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace MiddlewarePipeline.Api.Tests;

/// <summary>Guarda los mensajes de log, junto con sus scopes, para que los tests puedan hacer asserts sobre ellos.</summary>
public sealed class LogCollector : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyList<LogEntry> Entries => [.. _entries];

    internal IExternalScopeProvider Scopes { get; private set; } = new LoggerExternalScopeProvider();

    public ILogger CreateLogger(string categoryName) => new CollectingLogger(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => Scopes = scopeProvider;

    internal void Add(LogEntry entry) => _entries.Enqueue(entry);

    public void Dispose()
    {
    }
}
