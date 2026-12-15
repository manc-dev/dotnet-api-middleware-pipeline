namespace MiddlewarePipeline.Api.Presentation.Contracts;

public sealed record SlowResponse(int RequestedDelayMs, string Message);
