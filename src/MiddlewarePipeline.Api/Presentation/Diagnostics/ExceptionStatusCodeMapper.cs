namespace MiddlewarePipeline.Api.Presentation.Diagnostics;

/// <summary>
/// Mapea excepciones a códigos de estado HTTP. Lo usan tanto el middleware de excepciones propio como el
/// integrado (mediante StatusCodeSelector), así que cambiar entre ellos no altera los códigos de estado.
/// </summary>
public static class ExceptionStatusCodeMapper
{
    public static int GetStatusCode(Exception exception) => exception switch
    {
        // La lanza el servidor ante peticiones mal formadas. Ya conoce su código de estado (400, 413...).
        BadHttpRequestException badRequest => badRequest.StatusCode,

        // Una dependencia tardó demasiado: el fallo está aguas arriba, no en la petición del cliente.
        TimeoutException => StatusCodes.Status504GatewayTimeout,

        // NO mapear tipos genéricos como ArgumentException a 400. Suelen ser bugs de nuestro propio código,
        // y presentarlos como errores del cliente los ocultaría.
        _ => StatusCodes.Status500InternalServerError,
    };
}
