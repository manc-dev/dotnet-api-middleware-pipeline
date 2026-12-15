namespace MiddlewarePipeline.Api.Presentation.Contracts;

public sealed record ProfileResponse(string? Name, IReadOnlyList<string> Roles);
