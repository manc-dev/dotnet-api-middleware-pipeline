namespace MiddlewarePipeline.Api.Presentation.Contracts;

public sealed record PipelineOrderResponse(IReadOnlyList<string> StepsSoFar, string Note);
