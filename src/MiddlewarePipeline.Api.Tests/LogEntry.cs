using Microsoft.Extensions.Logging;

namespace MiddlewarePipeline.Api.Tests;

public sealed record LogEntry(LogLevel Level, string Message, string Scopes, Exception? Exception);
