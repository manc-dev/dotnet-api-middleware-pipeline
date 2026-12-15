namespace MiddlewarePipeline.Api.Presentation.Contracts;

public sealed record DiagnosticsResponse(
    string Environment,
    string Framework,
    string? Endpoint,
    string CorrelationId);
