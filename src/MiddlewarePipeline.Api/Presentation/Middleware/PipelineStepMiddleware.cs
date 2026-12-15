using MiddlewarePipeline.Api.Presentation.Diagnostics;

namespace MiddlewarePipeline.Api.Presentation.Middleware;

/// <summary>
/// Material didáctico: registra en el log cuándo entra y sale una petición. Se registra tres veces, como A, B y C, para
/// <c>GET /api/diagnostics/pipeline-order</c>.
/// </summary>
/// <param name="next">El siguiente middleware, proporcionado por el framework.</param>
/// <param name="logger">Se resuelve mediante inyección de dependencias.</param>
/// <param name="name">Lo proporciona el registro: <c>UseMiddleware&lt;PipelineStepMiddleware&gt;("A")</c>.</param>
public sealed partial class PipelineStepMiddleware(
    RequestDelegate next,
    ILogger<PipelineStepMiddleware> logger,
    string name)
{
    // PipelineTrace es scoped. Un middleware convencional se crea una sola vez para toda la aplicación, así que los servicios
    // scoped deben ser parámetros de InvokeAsync, que se resuelven desde el scope de la petición actual.
    public async Task InvokeAsync(HttpContext context, PipelineTrace trace)
    {
        LogStep(name, "request in");
        trace.Add($"{name}: request in");

        // Prueba ?stopAt=B para ver el cortocircuito: B responde, C y el controlador nunca se ejecutan, pero A sigue
        // recibiendo su "response out" porque está esperando en su propio "await next".
        if (string.Equals(context.Request.Query["stopAt"], name, StringComparison.OrdinalIgnoreCase))
        {
            LogStep(name, "SHORT-CIRCUIT, next() is not called");
            trace.Add($"{name}: short-circuit");
            await context.Response.WriteAsJsonAsync(
                new { stepsSoFar = trace.Steps, note = $"Middleware {name} answered without calling next()." },
                context.RequestAborted);
            return;
        }

        await next(context);

        LogStep(name, "response out");
    }

    [LoggerMessage(EventId = 1401, Level = LogLevel.Information, Message = "[{Step}] {Phase}")]
    private partial void LogStep(string step, string phase);
}
