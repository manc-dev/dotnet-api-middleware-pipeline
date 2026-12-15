using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Options;
using MiddlewarePipeline.Api.Presentation.Options;

namespace MiddlewarePipeline.Api.Presentation.Middleware;

/// <summary>Mide cada petición, avisa de las lentas y, opcionalmente, informa del tiempo en una cabecera.</summary>
/// <remarks>
/// <para><b>Cuándo usarlo:</b> para encontrar endpoints lentos sin un stack de monitorización completo. Para percentiles y dashboards,
/// usa mejor la métrica integrada <c>http.server.request.duration</c>.</para>
/// <para><b>Dónde registrarlo:</b> cerca del principio. Solo se mide lo que se ejecuta después de este middleware.</para>
/// <para><b>Ejemplo:</b> <c>GET /api/diagnostics/slow?delayMs=800</c> devuelve una cabecera <c>X-Response-Time-Ms</c> de
/// algo más de 800 y registra un warning, porque supera el umbral configurado.</para>
/// </remarks>
public sealed partial class RequestTimingMiddleware(
    RequestDelegate next,
    ILogger<RequestTimingMiddleware> logger,
    IOptionsMonitor<RequestTimingOptions> options) // IOptionsMonitor es singleton: es seguro en este constructor.
{
    public const string HeaderName = "X-Response-Time-Ms";

    public async Task InvokeAsync(HttpContext context)
    {
        var settings = options.CurrentValue;

        // Misma precisión que Stopwatch.StartNew(), sin crear un objeto Stopwatch por petición.
        var startTimestamp = Stopwatch.GetTimestamp();

        if (settings.IncludeResponseHeader)
        {
            // Las cabeceras no pueden cambiar una vez que empieza el body, y cuando "await next" vuelve normalmente ya ha empezado.
            // Por eso la cabecera indica el tiempo hasta que la respuesta EMPEZÓ; el log indica el total.
            context.Response.OnStarting(() =>
            {
                var elapsed = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
                context.Response.Headers[HeaderName] = elapsed.ToString("F1", CultureInfo.InvariantCulture);
                return Task.CompletedTask;
            });
        }

        try
        {
            await next(context);
        }
        finally
        {
            // "finally" porque las peticiones fallidas suelen ser las lentas (timeouts, por ejemplo).
            var elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;

            if (elapsedMs >= settings.SlowRequestThresholdMs)
            {
                LogSlowRequest(
                    context.Request.Method, context.Request.Path, elapsedMs, settings.SlowRequestThresholdMs);
            }
            else
            {
                LogRequestDuration(context.Request.Method, context.Request.Path, elapsedMs);
            }
        }
    }

    [LoggerMessage(EventId = 1101, Level = LogLevel.Warning,
        Message = "Slow request: {Method} {Path} took {ElapsedMs:F1} ms (threshold {ThresholdMs} ms)")]
    private partial void LogSlowRequest(string method, PathString path, double elapsedMs, int thresholdMs);

    [LoggerMessage(EventId = 1102, Level = LogLevel.Debug, Message = "{Method} {Path} took {ElapsedMs:F1} ms")]
    private partial void LogRequestDuration(string method, PathString path, double elapsedMs);
}
