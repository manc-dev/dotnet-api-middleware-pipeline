using MiddlewarePipeline.Api.Presentation.Middleware;

namespace MiddlewarePipeline.Api.Presentation.Extensions;

/// <summary>
/// Un método "Use..." por cada middleware propio. Es la misma convención que sigue el framework: Program.cs
/// se lee como una lista de pasos, y las clases de middleware quedan como detalle de implementación.
/// </summary>
public static class MiddlewareExtensions
{
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>();

    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestLoggingMiddleware>();

    public static IApplicationBuilder UseRequestTiming(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestTimingMiddleware>();

    public static IApplicationBuilder UseGlobalExceptionHandling(this IApplicationBuilder app) =>
        app.UseMiddleware<GlobalExceptionHandlingMiddleware>();

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestResponseHeaderMiddleware>();

    /// <summary>Requiere que MaintenanceModeMiddleware esté registrado en DI, porque implementa IMiddleware.</summary>
    public static IApplicationBuilder UseMaintenanceMode(this IApplicationBuilder app) =>
        app.UseMiddleware<MaintenanceModeMiddleware>();

    /// <summary>Añade un paso de logging de "entrada/salida". El argumento se pasa al constructor del middleware.</summary>
    public static IApplicationBuilder UsePipelineStep(this IApplicationBuilder app, string name) =>
        app.UseMiddleware<PipelineStepMiddleware>(name);
}
