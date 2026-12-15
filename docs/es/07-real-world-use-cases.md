# 07 - Casos de uso reales

[English](../en/07-real-world-use-cases.md) | **Español**

Anterior: [06 - Ramas](06-branching-and-short-circuiting.md) | [README](../../README.es.md) | Siguiente: [08 - Buenas prácticas](08-best-practices.md)

Cada caso termina con un veredicto: ¿es el middleware realmente la mejor solución?

| # | Escenario | ¿Middleware? |
|---|---|---|
| 1 | Gestión de excepciones | Sí, el integrado |
| 2 | Log de peticiones | Sí |
| 3 | Ids de correlación | Sí, para la mitad del problema |
| 4 | Autenticación y autorización | Sí, el integrado |
| 5 | Limitación de peticiones | Sí, el integrado, más el gateway |
| 6 | CORS | Sí, el integrado |
| 7 | Modo de mantenimiento | Si no puede hacerlo la infraestructura |
| 8 | Cabeceras de seguridad | Sí, o el proxy |
| 9 | Monitorización del rendimiento | Primero las métricas integradas |
| 10 | Filtrado por IP | Como capa adicional |
| 11 | Validación de peticiones | **No** |
| 12 | Versionado de la API | **No** |

## 1. Gestión centralizada de excepciones

**Escenario.** Una aplicación móvil consume tu API. Unos errores llegan como HTML, otros como texto plano y uno muestra la traza de la pila. La aplicación no sabe interpretarlos.

**Solución.** Un solo componente produce todos los errores, como Problem Details. Los controladores no tienen `try/catch`, salvo donde de verdad puedan *recuperarse* de un fallo, con un reintento o un valor alternativo.

```csharp
builder.Services.AddProblemDetails();
app.UseExceptionHandler();
app.UseStatusCodePages(); // 404, 401... sin excepción
```

**Veredicto: middleware, el integrado.** Un filtro de excepciones de MVC no vería los errores que ocurren fuera de los controladores. Trata los resultados esperados, como «no encontrado», con valores de retorno. Consulta [04](04-custom-middleware.md#gestión-global-de-excepciones).

## 2. Log de peticiones y observabilidad

**Escenario.** «La API iba lenta sobre las tres». Sin un registro por petición, solo puedes hacer conjeturas.

**Solución.** Una entrada estructurada por petición, que permite consultas como «`StatusCode >= 500` por `Path` en la última hora».

**Veredicto: middleware.** Cubre todas las peticiones, incluidas las que nunca llegan a un controlador. Usa `UseHttpLogging()` si necesitas cabeceras o cuerpos. Los logs explican peticiones *concretas*; para tendencias y alertas, usa métricas.

## 3. Ids de correlación en microservicios

**Escenario.** Falla un pedido. Orders, Payments y Stock tienen miles de entradas de log de ese minuto cada uno.

**Solución.** Tiene dos mitades. El middleware se ocupa de las peticiones *entrantes*. Para las *salientes* necesitas un `DelegatingHandler`, que es como un middleware para `HttpClient`:

```csharp
public sealed class CorrelationIdHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (accessor.HttpContext is { } context)
        {
            request.Headers.TryAddWithoutValidation(
                CorrelationIdMiddleware.HeaderName, context.GetCorrelationId());
        }

        return base.SendAsync(request, cancellationToken);
    }
}
```

```csharp
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<CorrelationIdHandler>();
builder.Services.AddHttpClient("payments").AddHttpMessageHandler<CorrelationIdHandler>();
```

**Veredicto: middleware más un handler.** En los mensajes de una cola, copia el id en las propiedades del mensaje. Para trazas distribuidas completas, usa OpenTelemetry.

## 4. Autenticación y autorización

**Escenario.** Los clientes ven sus propios pedidos, y el personal de soporte los de todos.

**Solución.** Tres niveles, cada uno en su sitio:

| Pregunta | Dónde |
|---|---|
| ¿Quién es? | Middleware de autenticación y el handler de un esquema |
| ¿Puede este *tipo* de usuario llamar a este endpoint? | Middleware de autorización, `[Authorize(Policy = "...")]` |
| ¿Puede *este* usuario ver *este* pedido? | En la acción o el servicio, una vez cargado el pedido |

```csharp
var result = await authorizationService.AuthorizeAsync(User, order, "CanViewOrder");
if (!result.Succeeded)
{
    return Forbid();
}
```

**Veredicto: middleware integrado.** Nunca escribas tu propio middleware de validación de tokens. La tercera pregunta no puede responderse en un middleware, que no conoce el pedido.

## 5. Limitación de peticiones

**Escenario.** El script de un cliente, con un error, envía 500 peticiones por segundo y lo sufren todos los demás.

**Solución.** Limita por cliente, responde con 429 y `Retry-After`, y aplica límites más estrictos a los endpoints costosos con `[EnableRateLimiting("reports")]`.

**Veredicto: middleware integrado, más el gateway.** El middleware conoce a tus usuarios y sus planes. No puede parar un ataque DDoS: para entonces el tráfico ya ha llegado a tu servidor. Además, cuenta por instancia.

## 6. CORS para aplicaciones frontend

**Escenario.** La aplicación de React en `http://localhost:5173` llama a la API en `http://localhost:5080`, y el navegador la bloquea.

**Solución.** Permite exactamente ese origen y lee la lista de la configuración, porque cambia en cada entorno:

```json
"Cors": { "AllowedOrigins": [ "https://app.example.com" ] }
```

**Veredicto: middleware integrado.** Mejor aún, evita el problema: si un proxy sirve el frontend y la API desde el mismo origen, no necesitas CORS. Escribir las cabeceras a mano suele salir mal, normalmente en las peticiones preflight.

## 7. Modo de mantenimiento durante los despliegues

**Escenario.** Una migración reescribe una tabla grande durante dos minutos. La versión anterior del código no funciona con el esquema nuevo.

**Solución.** Activa el modo de mantenimiento, migra, despliega y desactívalo. Los clientes reciben 503 con `Retry-After`, y los health checks siguen funcionando.

**Veredicto: primero el balanceador, si lo controlas.** Si no, el middleware es una opción razonable. Lo mejor es no necesitarlo, haciendo las migraciones en pasos compatibles: añade la columna nueva, despliega y después elimina la antigua.

## 8. Cabeceras de seguridad

**Escenario.** Una revisión de seguridad señala que faltan cabeceras.

**Solución.** [`RequestResponseHeaderMiddleware`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs), con una Content-Security-Policy ajustada a tu frontend.

**Veredicto: middleware o proxy inverso, pero solo uno.** Si los dos envían una Content-Security-Policy, el navegador aplica *ambas*, y la combinación puede bloquear contenido legítimo. La aplicación es mejor sitio si la política necesita un nonce por respuesta.

## 9. Medición de tiempos y monitorización del rendimiento

**Escenario.** Quieres saber qué endpoints son lentos antes de que te lo digan los clientes.

**Solución.** ASP.NET Core ya publica la métrica `http.server.request.duration`, con ruta y estado. Puedes verla sin cambiar código con la herramienta [`dotnet-counters`](https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters):

```powershell
dotnet-counters monitor -n MiddlewarePipeline.Api --counters Microsoft.AspNetCore.Hosting
```

**Veredicto: métricas integradas con OpenTelemetry.** El middleware de tiempos es útil para un simple aviso en los logs o una cabecera durante el desarrollo. Te dice *qué* petición es lenta, no *por qué*. Para eso necesitas trazas o un profiler.

## 10. Filtrado por IP

**Escenario.** Solo la red de la oficina puede usar `/api/admin`.

```csharp
public sealed class AdminIpFilterMiddleware(RequestDelegate next)
{
    private static readonly System.Net.IPNetwork AllowedNetwork = System.Net.IPNetwork.Parse("10.20.0.0/16");

    public Task InvokeAsync(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;

        // En sockets de doble pila, una dirección IPv4 llega como ::ffff:10.20.0.5.
        if (address is { IsIPv4MappedToIPv6: true })
        {
            address = address.MapToIPv4();
        }

        if (context.Request.Path.StartsWithSegments("/api/admin")
            && (address is null || !AllowedNetwork.Contains(address)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        return next(context);
    }
}
```

**Advertencias**

- Una dirección IP no es una identidad. Las oficinas, las VPN y las redes móviles comparten direcciones. Combínalo siempre con autenticación.
- Detrás de un proxy, `RemoteIpAddress` es la del proxy. Necesitas [cabeceras reenviadas](03-built-in-middleware.md#cabeceras-reenviadas) con proxies conocidos.
- **Nunca** leas `X-Forwarded-For` por tu cuenta. Cualquier cliente puede escribir `X-Forwarded-For: 10.20.0.5`.

**Veredicto: primero el firewall, el grupo de seguridad o el gateway.** Rechazan el tráfico antes de que use tus recursos. El middleware es una capa adicional. Si la regla afecta a pocas acciones, una política de autorización la expresa mejor.

## 11. Validación de peticiones

**Escenario.** «El precio debe ser positivo». Alguien propone un middleware de validación.

**Por qué no.** En ese punto todavía no existe un `CreateProductRequest`, solo una secuencia de bytes. El middleware tendría que leer el cuerpo, averiguar el tipo, deserializarlo, validarlo y rebobinar el stream, y después MVC lo repetiría todo. Además tendría que conocer las reglas de cada endpoint.

| Tipo de validación | Dónde |
|---|---|
| Límites de tamaño y de protocolo | El servidor: límites de Kestrel, `[RequestSizeLimit]` |
| Formato: obligatorio, longitud, rango | Atributos en el DTO. `[ApiController]` devuelve el 400 |
| Una cabecera que exigen algunas acciones | Filtro de acción |
| Negocio: «hay existencias suficientes» | Código de dominio o servicio |

```csharp
public sealed record CreateProductRequest(
    [Required, StringLength(100, MinimumLength = 2)] string Name,
    [Range(0.01, 1_000_000)] decimal Price);
```

Un filtro, para comparar. Puede ver el estado del modelo y aplicarse a acciones concretas:

```csharp
public sealed class RequireTenantHeaderAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.HttpContext.Request.Headers.ContainsKey("X-Tenant-Id"))
        {
            context.ModelState.AddModelError("X-Tenant-Id", "The X-Tenant-Id header is required.");
            context.Result = new BadRequestObjectResult(new ValidationProblemDetails(context.ModelState));
        }
    }
}
```

**Pruébalo:** `POST /api/products` con un nombre vacío y precio 0.

**Veredicto: no es middleware.**

## 12. Versionado de la API

**Escenario.** Deben convivir `/api/v1/orders` y `/api/v2/orders`.

**Por qué no.** Elegir el código de una versión es elegir un *endpoint*, y ese es el trabajo del enrutamiento. Un middleware que reescribe rutas o crea ramas con `MapWhen` duplica el enrutamiento. Las herramientas que dependen de los metadatos de los endpoints, como OpenAPI, describirían entonces algo distinto de lo que ocurre.

```csharp
[ApiController]
[Route("api/v2/orders")]
public sealed class OrdersV2Controller : ControllerBase { /* ... */ }
```

Para versiones en una cabecera o en la query string, avisos de obsolescencia y compatibilidad con OpenAPI, usa el paquete [`Asp.Versioning.Mvc`](https://github.com/dotnet/aspnet-api-versioning).

**Dónde sí encaja un middleware:** en lo que *rodea* al versionado. Por ejemplo, añadir la cabecera `Sunset` a todas las respuestas de `/api/v1`, o registrar qué clientes la siguen usando.

**Veredicto: no es middleware para la selección; quizá sí para lo que la rodea.**

## Referencias

- [HTTP logging](https://learn.microsoft.com/aspnet/core/fundamentals/http-logging/)
- [Outgoing request middleware (`DelegatingHandler`)](https://learn.microsoft.com/aspnet/core/fundamentals/http-requests)
- [Resource-based authorization](https://learn.microsoft.com/aspnet/core/security/authorization/resourcebased)
- [Model validation](https://learn.microsoft.com/aspnet/core/mvc/models/validation)
- [RFC 8594: the Sunset header](https://www.rfc-editor.org/rfc/rfc8594)
