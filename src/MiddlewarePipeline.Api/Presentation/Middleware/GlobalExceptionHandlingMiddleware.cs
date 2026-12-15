using Microsoft.AspNetCore.Mvc;
using MiddlewarePipeline.Api.Presentation.Extensions;
using MiddlewarePipeline.Api.Presentation.Diagnostics;

namespace MiddlewarePipeline.Api.Presentation.Middleware;

/// <summary>Convierte las excepciones no controladas en una respuesta Problem Details (RFC 9457) coherente y registrada en el log.</summary>
/// <remarks>
/// <para><b>Cuándo usarlo:</b> para aprender cómo funciona el manejo de excepciones, o cuando necesitas un control que el handler
/// integrado no ofrece. En otro caso, mejor <c>UseExceptionHandler()</c> con <c>AddProblemDetails()</c>;
/// pon <c>ExceptionHandling:UseBuiltIn</c> a <c>true</c> para compararlos.</para>
/// <para><b>Dónde registrarlo:</b> pronto. Un try/catch alrededor de <c>next</c> solo captura lo que se ejecuta después.</para>
/// <para><b>Ejemplo:</b> <c>GET /api/diagnostics/error</c> devuelve un 500 con un body
/// <c>application/problem+json</c>.</para>
/// </remarks>
public sealed partial class GlobalExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionHandlingMiddleware> logger,
    IHostEnvironment environment)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // El cliente se desconectó. No queda nadie para leer la respuesta y nada está roto, así que esto
            // no es un error. 499 es un código no estándar muy usado; aquí solo sirve para que el log sea claro.
            LogClientDisconnected();

            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            }
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            // Si la respuesta YA ha empezado, el código de estado y las cabeceras ya se enviaron, y escribir un error JSON
            // solo corrompería el body. El filtro de arriba deja que esa excepción siga hasta el servidor, que
            // cierra la conexión para que el cliente sepa que la respuesta está incompleta.
            await HandleExceptionAsync(context, exception);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        // La excepción completa, con su stack trace, va a los logs...
        LogUnhandledException(exception, context.Request.Method, context.Request.Path);

        // ...y el cliente recibe una respuesta limpia. Clear() descarta las cabeceras que el endpoint fallido había puesto,
        // como un Content-Type o un Cache-Control que permitiría a los proxies almacenar este error.
        context.Response.Clear();
        context.Response.Headers.CacheControl = "no-store";

        var problem = new ProblemDetails
        {
            Status = ExceptionStatusCodeMapper.GetStatusCode(exception),
            Instance = context.Request.Path,

            // Los mensajes de excepción pueden revelar SQL, rutas de archivos o nombres de host. Solo los ven los desarrolladores.
            Detail = environment.IsDevelopment()
                ? exception.Message
                : "An unexpected error occurred. Quote the correlation id when contacting support.",
        };

        if (environment.IsDevelopment())
        {
            problem.Extensions["exceptionType"] = exception.GetType().FullName;
        }

        await context.WriteProblemAsync(problem);
    }

    [LoggerMessage(EventId = 1201, Level = LogLevel.Error, Message = "Unhandled exception while processing {Method} {Path}")]
    private partial void LogUnhandledException(Exception exception, string method, PathString path);

    [LoggerMessage(EventId = 1202, Level = LogLevel.Information, Message = "The client disconnected before the response was ready")]
    private partial void LogClientDisconnected();
}
