namespace MiddlewarePipeline.Api.Presentation.Options;

/// <summary>Configuración de <c>MaintenanceModeMiddleware</c> (sección "Maintenance").</summary>
public sealed class MaintenanceModeOptions
{
    public const string SectionName = "Maintenance";

    public bool Enabled { get; init; }

    /// <summary>Valor de la cabecera Retry-After, que indica a los clientes bien educados cuándo volver.</summary>
    public int RetryAfterSeconds { get; init; } = 120;

    public string Message { get; init; } = "The API is undergoing maintenance.";

    /// <summary>Prefijos de ruta que siguen funcionando durante el mantenimiento, como los health probes.</summary>
    // Vacía a propósito: el binder de configuración AÑADE elementos a una colección por defecto no vacía
    // en lugar de reemplazarla, así que un valor por defecto aquí nunca se podría quitar desde appsettings.json.
    public string[] BypassPaths { get; init; } = [];
}
