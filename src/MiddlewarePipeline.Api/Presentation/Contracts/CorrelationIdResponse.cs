namespace MiddlewarePipeline.Api.Presentation.Contracts;

public sealed record CorrelationIdResponse(string CorrelationId, string Explanation);
