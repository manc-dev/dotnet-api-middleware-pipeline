using Microsoft.AspNetCore.Mvc;
using MiddlewarePipeline.Api.Presentation.Middleware;

namespace MiddlewarePipeline.Api.Presentation.Extensions;

public static class HttpContextExtensions
{
    /// <summary>
    /// Devuelve el correlation id guardado por <see cref="CorrelationIdMiddleware"/>. Si ese middleware no se ha
    /// ejecutado, recurre al identificador propio del servidor.
    /// </summary>
    public static string GetCorrelationId(this HttpContext context) =>
        context.Items[CorrelationIdMiddleware.ItemKey] as string ?? context.TraceIdentifier;

    /// <summary>Escribe una respuesta Problem Details (RFC 9457) desde un middleware.</summary>
    public static async Task WriteProblemAsync(this HttpContext context, ProblemDetails problem)
    {
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        // IProblemDetailsService aplica los valores por defecto (type, traceId) y la personalización de Program.cs,
        // de modo que los errores escritos por un middleware son iguales a los que producen los controladores.
        var problemDetailsService = context.RequestServices.GetRequiredService<IProblemDetailsService>();

        var written = await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
        });

        if (!written)
        {
            // Ningún writer coincide con la cabecera Accept (por ejemplo "Accept: text/html").
            // Un error en un formato no solicitado es más útil que una respuesta vacía.
            await context.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json",
                cancellationToken: context.RequestAborted);
        }
    }
}
