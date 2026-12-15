namespace MiddlewarePipeline.Api.Presentation.Options;

/// <summary>Una entrada de <see cref="DemoAuthenticationOptions.ApiKeys"/>.</summary>
public sealed class DemoApiKey
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public required string Role { get; init; }
}
