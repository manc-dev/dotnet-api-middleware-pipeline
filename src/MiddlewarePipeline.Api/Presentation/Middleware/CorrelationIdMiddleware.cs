namespace MiddlewarePipeline.Api.Presentation.Middleware;

/// <summary>
/// Da a cada petición un identificador que la acompaña por los logs, las respuestas y los servicios posteriores.
/// </summary>
/// <remarks>
/// <para><b>Cuándo usarlo:</b> cuando una acción del usuario atraviesa varios servicios, o soporte necesita un id para buscar.</para>
/// <para><b>Dónde registrarlo:</b> el primero, para que todas las entradas de log posteriores, errores incluidos, lleven el id.</para>
/// <para>
/// <b>Ejemplo:</b> <c>GET /api/diagnostics/correlation-id</c> devuelve el id en el body y en la cabecera
/// <c>X-Correlation-ID</c>. Si envías tú esa cabecera con un GUID, vuelve el mismo valor.
/// </para>
/// </remarks>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-ID";

    // Una clave de tipo object no puede colisionar con una clave string elegida por otro componente.
    public static readonly object ItemKey = new();

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = GetOrCreateCorrelationId(context.Request);

        // HttpContext.Items vive exactamente lo que dura la petición: el lugar adecuado para datos por petición.
        context.Items[ItemKey] = correlationId;

        // OnStarting se ejecuta justo antes de enviar las cabeceras. Poner la cabecera ahí, en lugar de ahora,
        // hace que sobreviva a los manejadores de excepciones, que limpian la respuesta antes de escribir un error.
        // Además sustituye el id antiguo que, si no, repetiría una respuesta cacheada.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // Toda entrada de log escrita dentro de este scope, desde cualquier clase, incluye el correlation id.
        using (logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
        {
            await next(context);
        }
    }

    private static string GetOrCreateCorrelationId(HttpRequest request)
    {
        // Los valores de cabecera son entrada no confiable que acaba en nuestros logs. Aceptar solo GUIDs rechaza
        // líneas de log falsificadas y valores demasiado grandes.
        return Guid.TryParse(request.Headers[HeaderName], out var incomingId)
            ? incomingId.ToString()
            : Guid.NewGuid().ToString();
    }
}
