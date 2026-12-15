namespace MiddlewarePipeline.Api.Presentation.Options;

/// <summary>Claves de API aceptadas por el esquema de autenticación de demo (sección "DemoAuthentication").</summary>
public sealed class DemoAuthenticationOptions
{
    public const string SectionName = "DemoAuthentication";

    public DemoApiKey[] ApiKeys { get; init; } = [];
}
