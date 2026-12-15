namespace MiddlewarePipeline.Api.Presentation.Contracts;

public sealed record ApiIndexResponse(string Name, IReadOnlyList<EndpointLink> Endpoints);
