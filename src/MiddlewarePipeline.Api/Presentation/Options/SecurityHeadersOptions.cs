namespace MiddlewarePipeline.Api.Presentation.Options;

/// <summary>Configuración de <c>RequestResponseHeaderMiddleware</c> (sección "SecurityHeaders").</summary>
public sealed class SecurityHeadersOptions
{
    public const string SectionName = "SecurityHeaders";

    /// <summary>
    /// La política depende de lo que sirve la aplicación. Una API que nunca devuelve HTML puede usar la
    /// más estricta (este valor por defecto). Este proyecto también sirve una página estática, así que appsettings.json la relaja.
    /// </summary>
    public string ContentSecurityPolicy { get; init; } = "default-src 'none'; frame-ancestors 'none'";

    public string ReferrerPolicy { get; init; } = "strict-origin-when-cross-origin";
}
