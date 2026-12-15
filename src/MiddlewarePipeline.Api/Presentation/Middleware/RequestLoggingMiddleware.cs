using System.Diagnostics;

namespace MiddlewarePipeline.Api.Presentation.Middleware;

/// <summary>Escribe una entrada de log estructurada por petición: marca de tiempo, método, ruta, código de estado y duración.</summary>
/// <remarks>
/// <para><b>Cuándo usarlo:</b> cuando quieres una entrada concisa y buscable por petición. El
/// <c>UseHttpLogging()</c> integrado es mejor opción para registrar cabeceras o bodies concretos.</para>
/// <para><b>Dónde registrarlo:</b> después del correlation id (para que las entradas lo lleven) y fuera del manejo de excepciones
/// (para que vea el código de estado final, como 500, en lugar de una excepción).</para>
/// <para><b>Ejemplo:</b> <c>GET /api/products</c> registra
/// <c>HTTP GET /api/products responded 200 in 12.3 ms (started 2026-01-01T10:00:00.0000000+00:00)</c>.</para>
/// </remarks>
public sealed partial class RequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestLoggingMiddleware> logger,
    TimeProvider timeProvider)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var startedAt = timeProvider.GetUtcNow();
        var startTimestamp = Stopwatch.GetTimestamp();

        try
        {
            await next(context);
        }
        catch
        {
            // Solo se llega aquí cuando una excepción escapa del manejador de excepciones, normalmente porque la respuesta
            // ya había empezado. StatusCode aún puede indicar 200 en este punto, así que registrarlo sería engañoso.
            LogRequestFailed(
                context.Request.Method, context.Request.Path, Elapsed(startTimestamp), startedAt);
            throw;
        }

        // El código después de "await next" se ejecuta a la vuelta, cuando ya se conoce el código de estado.
        LogRequestCompleted(
            context.Request.Method,
            context.Request.Path,
            context.Response.StatusCode,
            Elapsed(startTimestamp),
            startedAt);
    }

    private static double Elapsed(long startTimestamp) =>
        Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

    // Cabeceras, bodies y query strings se omiten a propósito: es donde aparecen contraseñas, tokens y
    // datos personales. Mejor registrar una lista permitida de campos seguros que intentar ocultar los peligrosos.
    //
    // [LoggerMessage] genera el código de logging en tiempo de compilación. Evita el boxing y el parseo de plantillas,
    // lo que merece la pena en código que se ejecuta en cada petición.
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs:F1} ms (started {StartedAt:O})")]
    private partial void LogRequestCompleted(
        string method, PathString path, int statusCode, double elapsedMs, DateTimeOffset startedAt);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Error,
        Message = "HTTP {Method} {Path} failed with an unhandled exception after {ElapsedMs:F1} ms (started {StartedAt:O})")]
    private partial void LogRequestFailed(
        string method, PathString path, double elapsedMs, DateTimeOffset startedAt);
}
