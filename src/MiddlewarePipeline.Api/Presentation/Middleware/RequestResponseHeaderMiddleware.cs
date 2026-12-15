using Microsoft.Extensions.Options;
using MiddlewarePipeline.Api.Presentation.Options;

namespace MiddlewarePipeline.Api.Presentation.Middleware;

/// <summary>Añade cabeceras de seguridad que indican a los navegadores que activen protecciones para esta aplicación.</summary>
/// <remarks>
/// <para><b>Cuándo usarlo:</b> siempre que los navegadores puedan abrir tus respuestas, salvo que un reverse proxy ya las añada.</para>
/// <para><b>Dónde registrarlo:</b> antes de cualquier cosa que pueda producir una respuesta, incluidos los archivos estáticos.</para>
/// <para><b>Ejemplo:</b> <c>GET /index.html</c> incluye <c>Content-Security-Policy</c> y
/// <c>X-Content-Type-Options: nosniff</c>.</para>
/// </remarks>
public sealed class RequestResponseHeaderMiddleware(
    RequestDelegate next,
    IOptions<SecurityHeadersOptions> options)
{
    private readonly SecurityHeadersOptions _options = options.Value;

    // Este método solo registra un callback, así que devuelve directamente la tarea de next en lugar de usar async/await.
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;

            // TryAdd conserva un valor puesto por un endpoint, para que una página pueda tener su propia política.

            // No adivinar el tipo de contenido: impide que un archivo de texto subido se ejecute como script.
            headers.TryAdd("X-Content-Type-Options", "nosniff");

            // Protección contra clickjacking para navegadores antiguos. Los modernos usan "frame-ancestors" en la CSP.
            headers.TryAdd("X-Frame-Options", "DENY");

            // No enviar URLs completas, que pueden contener identificadores, a otros sitios.
            headers.TryAdd("Referrer-Policy", _options.ReferrerPolicy);

            // Restringe desde dónde se pueden cargar scripts, estilos, etc.: defensa en profundidad contra XSS.
            headers.TryAdd("Content-Security-Policy", _options.ContentSecurityPolicy);

            // X-XSS-Protection se omite a propósito. Los navegadores eliminaron el filtro que controlaba, y en los antiguos
            // podía introducir vulnerabilidades. Strict-Transport-Security lo envía UseHsts().
            return Task.CompletedTask;
        });

        return next(context);
    }
}
