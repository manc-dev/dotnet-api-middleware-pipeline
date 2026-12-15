using System.ComponentModel.DataAnnotations;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MiddlewarePipeline.Api.Presentation.Extensions;
using MiddlewarePipeline.Api.Presentation.Contracts;
using MiddlewarePipeline.Api.Presentation.Diagnostics;

namespace MiddlewarePipeline.Api.Presentation.Controllers;

/// <summary>Endpoints cuyo único propósito es hacer visible el comportamiento de los middleware.</summary>
[ApiController]
[Route("api/diagnostics")]
public sealed class DiagnosticsController(
    IHostEnvironment environment,
    ILogger<DiagnosticsController> logger) : ControllerBase
{
    public const string RateLimitPolicy = "demo-fixed-window";

    [HttpGet]
    public ActionResult<DiagnosticsResponse> Get() => new DiagnosticsResponse(
        environment.EnvironmentName,
        RuntimeInformation.FrameworkDescription,
        // Lo elige el middleware de enrutamiento. Es null en cualquier middleware que se ejecute antes de UseRouting().
        HttpContext.GetEndpoint()?.DisplayName,
        HttpContext.GetCorrelationId());

    /// <summary>Lanza una excepción a propósito. Usa <c>?kind=timeout</c> para una excepción que se mapea a otro código de estado.</summary>
    [HttpGet("error")]
    public IActionResult Error([FromQuery] string? kind = null)
    {
        // Representa el tipo de detalle interno que no debe llegar a los clientes en producción.
        throw kind == "timeout"
            ? new TimeoutException("The inventory service at inventory.internal:8443 did not answer.")
            : new InvalidOperationException("Simulated failure: could not connect to db.internal:5432.");
    }

    /// <summary>Espera antes de responder. Cancela la petición (Ctrl+C en curl) y la espera también se detiene.</summary>
    [HttpGet("slow")]
    public async Task<ActionResult<SlowResponse>> Slow(
        [FromQuery, Range(0, 10_000)] int delayMs = 800,
        // MVC lo enlaza con HttpContext.RequestAborted. Hay que pasarlo a cada llamada asíncrona para que el trabajo
        // se detenga cuando el cliente se desconecta.
        CancellationToken cancellationToken = default)
    {
        await Task.Delay(delayMs, cancellationToken);
        return new SlowResponse(delayMs, "Check the X-Response-Time-Ms header and the console output.");
    }

    [HttpGet("correlation-id")]
    public ActionResult<CorrelationIdResponse> CorrelationId()
    {
        // Aquí no se menciona el id, pero esta entrada lo incluye: viene del scope de log del middleware.
        logger.LogInformation("Reading the correlation id in the controller");

        return new CorrelationIdResponse(
            HttpContext.GetCorrelationId(),
            "The same value is in the X-Correlation-ID response header and in every log entry of this request.");
    }

    /// <summary>Envuelto por tres middleware de logging. Ver UseExecutionOrderDemo().</summary>
    [HttpGet("pipeline-order")]
    public ActionResult<PipelineOrderResponse> PipelineOrder([FromServices] PipelineTrace trace)
    {
        logger.LogInformation("[Controller] action executing");
        trace.Add("Controller: action executing");

        return new PipelineOrderResponse(
            trace.Steps,
            "The way back (C, B, A) happens after this body is produced, so look for it in the console.");
    }

    /// <summary>Permite 5 peticiones cada 10 segundos por cliente.</summary>
    [HttpGet("rate-limited")]
    [EnableRateLimiting(RateLimitPolicy)]
    public ActionResult<MessageResponse> RateLimited() =>
        new MessageResponse("Accepted. Send more than 5 requests within 10 seconds to get a 429.");
}
