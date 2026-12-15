using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MiddlewarePipeline.Api.Application;
using MiddlewarePipeline.Api.Infrastructure;
using MiddlewarePipeline.Api.Infrastructure.HealthChecks;
using MiddlewarePipeline.Api.Presentation.Authentication;
using MiddlewarePipeline.Api.Presentation.Controllers;
using MiddlewarePipeline.Api.Presentation.Diagnostics;
using MiddlewarePipeline.Api.Presentation.Extensions;
using MiddlewarePipeline.Api.Presentation.Middleware;
using MiddlewarePipeline.Api.Presentation.Options;

var builder = WebApplication.CreateBuilder(args);

// =====================================================================================================
// PARTE 1 - SERVICIOS. Aquí el orden de registro no importa, a diferencia de la parte 2.
// =====================================================================================================

// No anunciar el software del servidor en una cabecera "Server: Kestrel".
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

builder.Services.AddControllers();

builder.Services.Configure<RequestTimingOptions>(
    builder.Configuration.GetSection(RequestTimingOptions.SectionName));
builder.Services.Configure<MaintenanceModeOptions>(
    builder.Configuration.GetSection(MaintenanceModeOptions.SectionName));
builder.Services.Configure<SecurityHeadersOptions>(
    builder.Configuration.GetSection(SecurityHeadersOptions.SectionName));
builder.Services.Configure<DemoAuthenticationOptions>(
    builder.Configuration.GetSection(DemoAuthenticationOptions.SectionName));

// Cada capa interna registra sus propios servicios.
builder.Services.AddApplication();
builder.Services.AddInfrastructure();

// Una instancia por petición, compartida por los middleware y el controlador que la atienden.
builder.Services.AddScoped<PipelineTrace>();

// Solo las implementaciones de IMiddleware se registran en DI. Las clases de middleware convencionales no:
// UseMiddleware<T>() las crea por sí mismo.
builder.Services.AddScoped<MaintenanceModeMiddleware>();

// Bodies de error RFC 9457. La personalización se aplica igual a controladores y middleware.
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["correlationId"] = context.HttpContext.GetCorrelationId());

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .WithMethods("GET", "POST")
    .WithHeaders("Content-Type", CorrelationIdMiddleware.HeaderName, DemoApiKeyAuthenticationHandler.HeaderName)
    // El código del navegador solo puede leer unas pocas cabeceras básicas salvo que las demás se expongan explícitamente.
    .WithExposedHeaders(CorrelationIdMiddleware.HeaderName, RequestTimingMiddleware.HeaderName)));

builder.Services
    .AddAuthentication(DemoApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoApiKeyAuthenticationHandler>(
        DemoApiKeyAuthenticationHandler.SchemeName, configureOptions: null);
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    // El valor por defecto es 503, que sugiere erróneamente que el fallo es del servidor.
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Un contador por usuario, o por dirección IP para llamadas anónimas. Leer el usuario es el motivo
    // de que UseRateLimiter() vaya después de UseAuthentication() más abajo.
    options.AddPolicy(DiagnosticsController.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.User.Identity?.Name is { } user
                ? $"user:{user}"
                : $"ip:{context.Connection.RemoteIpAddress}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromSeconds(10),
            }));

    options.OnRejected = async (context, _) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        await context.HttpContext.WriteProblemAsync(new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many requests",
            Detail = "Request limit exceeded. Wait for the time in the Retry-After header.",
        });
    };
});

// EnableForHttps se queda en false (el valor por defecto): comprimir secretos junto con datos controlados por un atacante
// sobre HTTPS hace posible el ataque BREACH. Actívalo solo si tus respuestas no pueden verse afectadas.
builder.Services.AddResponseCompression();
builder.Services.AddRequestDecompression();
builder.Services.AddOutputCache();
builder.Services.AddResponseCaching();

var app = builder.Build();

// =====================================================================================================
// PARTE 2 - EL PIPELINE. Aquí el orden lo es todo: las peticiones van de arriba abajo y las respuestas vuelven hacia arriba.
// Este orden es el adecuado para ESTA aplicación. docs/es/05-middleware-order.md explica el razonamiento y las alternativas.
// =====================================================================================================

// 1. El primero, para que todas las entradas de log de más abajo lleven el correlation id.
app.UseCorrelationId();

// 2. Fuera del manejo de excepciones, para que registre el código de estado final (500) en lugar de ver una excepción.
app.UseRequestLogging();

// 3. Cerca del principio, porque solo mide lo que viene después.
app.UseRequestTiming();

// 4. Captura las excepciones de todo lo de abajo. Usar uno u otro, nunca los dos.
if (app.Configuration.GetValue<bool>("ExceptionHandling:UseBuiltIn"))
{
    app.UseExceptionHandler(new ExceptionHandlerOptions
    {
        StatusCodeSelector = ExceptionStatusCodeMapper.GetStatusCode,
    });
}
else
{
    app.UseGlobalExceptionHandling();
}

// 5. Da un body Problem Details a las respuestas de error que no lo tienen, como el 404 de URLs desconocidas y el 401.
app.UseStatusCodePages();

// 6. Antes de cualquier cosa que pueda responder, para que los archivos estáticos y las redirecciones también lleven las cabeceras.
app.UseSecurityHeaders();

// 7. HSTS hace que los navegadores recuerden usar HTTPS. No en Development: ese recuerdo sobreviviría a este proyecto.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// 8. Redirige a HTTPS cuando se conoce un puerto HTTPS. Con el launch profile "http" no lo hay, así que
//    registra un warning ("Failed to determine the https port for redirect") y deja pasar las peticiones.
app.UseHttpsRedirection();

// 9. Antes de todo lo que escribe un body que merezca la pena comprimir.
app.UseResponseCompression();

// 10. Cortocircuita cuando coincide un archivo, así que los archivos públicos se saltan todo el trabajo de abajo.
//     ¡Nada de wwwroot está protegido por el middleware de autorización!
app.UseStaticFiles();

// 11. Selecciona el endpoint, pero no lo ejecuta. Todo lo de abajo puede leer sus metadatos
//     ([Authorize], [EnableRateLimiting], [OutputCache]...).
app.UseRouting();

// 12. Antes de cualquier cosa que pueda rechazar una petición. Si no, los navegadores ocultan las respuestas 401, 429 y 503 tras
//     un error genérico de CORS. También responde a las peticiones preflight, que nunca llevan credenciales.
app.UseCors();

// 13. Antes de la autenticación, que a menudo depende de los sistemas en mantenimiento.
app.UseMaintenanceMode();

// 14. Después del modo mantenimiento, para demostrar la lista de exclusiones. Antes de la autenticación y el rate limiting,
//     porque los probes no tienen credenciales y no se deben limitar.
//     "live": el proceso responde. "ready": sus dependencias también funcionan.
app.UseHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.UseHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(ProductRepositoryHealthCheck.ReadyTag),
});

// 15. ¿Quién llama? Establece HttpContext.User.
app.UseAuthentication();

// 16. Después de la autenticación, para contar por usuario. Antes de la autorización, para que las llamadas rechazadas también cuenten.
app.UseRateLimiter();

// 17. ¿Tiene ese usuario permiso para hacer esto?
app.UseAuthorization();

// 18. Después de la autorización, para no gastar CPU en bodies de quien no tiene acceso.
app.UseRequestDecompression();

// 19. Después de la autorización: una respuesta cacheada nunca debe servirse a alguien que no puede verla.
app.UseOutputCache();

// 20. Una alternativa al output caching, activada para una ruta para poder comparar ambas.
//     Las aplicaciones reales eligen una. Además es un uso práctico de UseWhen.
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/api/caching/response"),
    branch => branch.UseResponseCaching());

// 21. Demos didácticas: /api/diagnostics/pipeline-order, /demos/* y /api/branching.
app.UseExecutionOrderDemo();
app.UseBranchingDemos();

// 22. Registra las acciones de los controladores como endpoints. El seleccionado se ejecuta al final del pipeline.
app.MapControllers();

app.Run();
