using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MiddlewarePipeline.Api.Presentation.Extensions;
using MiddlewarePipeline.Api.Presentation.Options;

namespace MiddlewarePipeline.Api.Presentation.Middleware;

/// <summary>Responde 503 Service Unavailable mientras el modo mantenimiento está activo, salvo en las rutas excluidas.</summary>
/// <remarks>
/// <para><b>Cuándo usarlo:</b> para ventanas cortas y planificadas, como una migración de base de datos incompatible. Si un balanceador o
/// gateway puede hacerlo, es preferible: también funciona con la aplicación parada.</para>
/// <para><b>Dónde registrarlo:</b> después de CORS, para que los clientes de navegador puedan leer el 503, y antes de la autenticación y
/// de cualquier cosa que necesite los sistemas en mantenimiento.</para>
/// <para><b>Ejemplo:</b> con <c>Maintenance:Enabled</c> a <c>true</c>, <c>GET /api/products</c> devuelve 503 con una cabecera
/// <c>Retry-After</c>, mientras que <c>GET /health/live</c> sigue devolviendo 200.</para>
/// <para>
/// Esta clase implementa <see cref="IMiddleware"/>, así que el contenedor la crea en cada petición y se puede inyectar
/// un servicio SCOPED en el constructor. IOptionsSnapshot es scoped: vuelve a leer las opciones en cada petición,
/// así que editar appsettings.json activa o desactiva el modo mantenimiento sin reiniciar. Un middleware convencional se crea
/// una sola vez, desde el provider raíz, que nunca debe proporcionar servicios scoped. El precio de IMiddleware es que la
/// clase debe registrarse en DI.
/// </para>
/// </remarks>
public sealed partial class MaintenanceModeMiddleware(
    IOptionsSnapshot<MaintenanceModeOptions> options,
    ILogger<MaintenanceModeMiddleware> logger) : IMiddleware
{
    // Con IMiddleware, "next" es un parámetro del método en lugar de un parámetro del constructor.
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var settings = options.Value;

        if (!settings.Enabled || IsBypassed(context.Request.Path, settings.BypassPaths))
        {
            await next(context);
            return;
        }

        LogRequestBlocked(context.Request.Method, context.Request.Path);

        context.Response.Headers.RetryAfter =
            settings.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        context.Response.Headers.CacheControl = "no-store";

        // "next" nunca se llama: esto es un cortocircuito. No se ejecuta nada registrado después de este middleware.
        await context.WriteProblemAsync(new ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,
            Title = "Service temporarily unavailable",
            Detail = settings.Message,
        });
    }

    private static bool IsBypassed(PathString path, string[] bypassPaths)
    {
        foreach (var bypassPath in bypassPaths)
        {
            // StartsWithSegments compara segmentos completos: "/health" coincide con "/health/live" pero no con
            // "/healthcare", que un simple string.StartsWith dejaría pasar.
            if (path.StartsWithSegments(bypassPath))
            {
                return true;
            }
        }

        return false;
    }

    [LoggerMessage(EventId = 1301, Level = LogLevel.Information, Message = "Maintenance mode blocked {Method} {Path}")]
    private partial void LogRequestBlocked(string method, PathString path);
}
