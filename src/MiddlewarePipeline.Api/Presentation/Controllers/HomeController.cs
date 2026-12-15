using Microsoft.AspNetCore.Mvc;
using MiddlewarePipeline.Api.Presentation.Contracts;

namespace MiddlewarePipeline.Api.Presentation.Controllers;

[ApiController]
[Route("/")]
public sealed class HomeController : ControllerBase
{
    /// <summary>Índice de todo lo que puedes probar.</summary>
    [HttpGet]
    public ActionResult<ApiIndexResponse> Get() => new ApiIndexResponse(
        "ASP.NET Core middleware pipeline - learning API",
        [
            new("GET", "/api/products", "Regular request, response compression"),
            new("GET", "/api/products/{id}", "404 as Problem Details"),
            new("POST", "/api/products", "Automatic validation, request decompression"),
            new("GET", "/api/diagnostics", "Environment and selected endpoint"),
            new("GET", "/api/diagnostics/error", "Global exception handling"),
            new("GET", "/api/diagnostics/slow?delayMs=800", "Request timing, cancellation"),
            new("GET", "/api/diagnostics/correlation-id", "Correlation ids"),
            new("GET", "/api/diagnostics/pipeline-order", "Execution order (watch the console)"),
            new("GET", "/api/diagnostics/pipeline-order?stopAt=B", "Short-circuiting"),
            new("GET", "/api/diagnostics/rate-limited", "Rate limiting"),
            new("GET", "/api/secure/profile", "Authentication (401)"),
            new("GET", "/api/secure/admin", "Authorization (403)"),
            new("GET", "/api/caching/output", "Output caching"),
            new("GET", "/api/caching/response", "Response caching"),
            new("GET", "/api/branching", "MapWhen and UseWhen"),
            new("GET", "/demos/use", "Use"),
            new("GET", "/demos/run", "Run"),
            new("GET", "/demos/map", "Map"),
            new("GET", "/index.html", "Static files"),
            new("GET", "/health/live", "Health checks: liveness"),
            new("GET", "/health/ready", "Health checks: readiness"),
        ]);
}
