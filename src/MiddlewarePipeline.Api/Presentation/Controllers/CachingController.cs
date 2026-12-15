using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using MiddlewarePipeline.Api.Presentation.Contracts;

namespace MiddlewarePipeline.Api.Presentation.Controllers;

/// <summary>Llama a cada endpoint dos veces. Mientras una respuesta está en caché, GeneratedAt no cambia.</summary>
[ApiController]
[Route("api/caching")]
public sealed class CachingController(TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Output caching: decide el SERVIDOR. Los clientes no pueden saltarse la caché.</summary>
    [HttpGet("output")]
    [OutputCache(Duration = 10)]
    public ActionResult<GeneratedAtResponse> CachedByServer() =>
        new GeneratedAtResponse(timeProvider.GetUtcNow(), "Cached on the server for 10 seconds.");

    /// <summary>
    /// Response caching: deciden las cabeceras HTTP. [ResponseCache] solo emite "Cache-Control: public,max-age=10".
    /// Los navegadores, los proxies y el middleware de response caching actúan según ella, y un cliente que envía
    /// "Cache-Control: no-cache" recibe una respuesta nueva.
    /// </summary>
    [HttpGet("response")]
    [ResponseCache(Duration = 10, Location = ResponseCacheLocation.Any)]
    public ActionResult<GeneratedAtResponse> CachedByHeaders() =>
        new GeneratedAtResponse(timeProvider.GetUtcNow(), "Cacheable for 10 seconds by anyone honoring Cache-Control.");
}
