namespace MiddlewarePipeline.Api.Presentation.Options;

/// <summary>Configuración de <c>RequestTimingMiddleware</c> (sección "RequestTiming").</summary>
public sealed class RequestTimingOptions
{
    public const string SectionName = "RequestTiming";

    /// <summary>Las peticiones que duran esto o más se registran como warnings.</summary>
    public int SlowRequestThresholdMs { get; init; } = 500;

    /// <summary>Si se expone a los clientes el tiempo transcurrido en una cabecera de respuesta.</summary>
    public bool IncludeResponseHeader { get; init; } = true;
}
