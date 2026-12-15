# 04 - Middleware propio

[English](../en/04-custom-middleware.md) | **Español**

Anterior: [03 - Middleware integrado](03-built-in-middleware.md) | [README](../../README.es.md) | Siguiente: [05 - Orden del middleware](05-middleware-order.md)

## Anatomía de una clase de middleware

```csharp
public sealed class ExampleMiddleware(
    RequestDelegate next,                        // Obligatorio: el resto del pipeline.
    ILogger<ExampleMiddleware> logger)           // Solo servicios singleton.
{
    public async Task InvokeAsync(
        HttpContext context,                     // Obligatorio, y siempre el primero.
        IMyScopedService service)                // Aquí van los servicios scoped.
    {
        // Antes
        await next(context);
        // Después
    }
}
```

No hay interfaz. `UseMiddleware<T>()` busca un método público llamado `InvokeAsync` (o `Invoke`) que devuelva `Task` y reciba primero un `HttpContext`. Por eso una errata es un error al arrancar, no al compilar.

### ¿Convencional o `IMiddleware`?

| | Convencional | `IMiddleware` |
|---|---|---|
| Instancias | Una para la aplicación | Una por petición (si se registra como scoped o transient) |
| Registro en el contenedor | No hace falta | Obligatorio |
| Servicios scoped | Parámetros de `InvokeAsync` | Constructor |
| Argumentos adicionales | `UseMiddleware<T>("A")` | `NotSupportedException` |
| ¿Puede guardar estado en campos? | Solo estado inmutable o seguro entre hilos | Sí, si no se registra como singleton |

Usa la forma convencional salvo que tengas un motivo para no hacerlo. Si olvidas registrar un `IMiddleware`, obtienes `No service for type '...' has been registered` en **cada petición**, y no al arrancar.

Si registras un `IMiddleware` como *singleton*, vuelves a las reglas del convencional: nada de servicios scoped en el constructor.

## Id de correlación

[`CorrelationIdMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/CorrelationIdMiddleware.cs)

**Propósito.** El clic de un usuario puede atravesar un gateway, tres servicios y una cola. Si todos registran el mismo id, una búsqueda devuelve la historia completa.

```mermaid
sequenceDiagram
    participant Client as Cliente
    participant Orders
    participant Payments
    Client->>Orders: POST /orders
    Note over Orders: No recibe id: genera "7f1c..."
    Orders->>Payments: POST /payments, X-Correlation-ID: 7f1c...
    Note over Payments: Recibe un id válido: lo usa
    Payments-->>Orders: 200, X-Correlation-ID: 7f1c...
    Orders-->>Client: 201, X-Correlation-ID: 7f1c...
```

**Cuándo usarlo.** Si hay varios servicios, o un equipo de soporte al que los clientes envían el id.

**Dónde.** El primero, para que todas las entradas de log lleven el id.

**Petición y respuesta**

```powershell
curl.exe -i http://localhost:5080/api/diagnostics/correlation-id -H "X-Correlation-ID: 7f1c2c1e-6a0f-4c57-9a3e-2d9d4a3b8c11"
```

```http
HTTP/1.1 200 OK
X-Correlation-ID: 7f1c2c1e-6a0f-4c57-9a3e-2d9d4a3b8c11

{"correlationId":"7f1c2c1e-6a0f-4c57-9a3e-2d9d4a3b8c11","explanation":"..."}
```

Envía `not-a-guid` en su lugar y obtendrás un id nuevo.

**Detalles en los que fijarse**

- El valor viene de fuera y acaba en los logs, así que se valida. Si tus clientes usan otro formato, acepta un conjunto reducido de caracteres con una longitud máxima.
- `BeginScope` añade el id a todas las entradas escritas durante la petición, incluidas las del framework. La consola lo muestra porque `IncludeScopes` está activado.
- El id sirve para *encontrar* cosas, nunca para la seguridad. Cualquiera puede enviar cualquier id.

**Alternativa integrada.** ASP.NET Core ya admite [W3C Trace Context](https://www.w3.org/TR/trace-context/): `HttpClient` envía la cabecera `traceparent` y los logs incluyen un `TraceId`. Con OpenTelemetry, prefiérelo para seguir trazas entre servicios. El id de correlación sigue siendo útil como valor sencillo que mostrar a los usuarios, o con sistemas que no admiten el estándar. [07](07-real-world-use-cases.md#3-ids-de-correlación-en-microservicios) muestra cómo reenviarlo.

## Log de peticiones

[`RequestLoggingMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestLoggingMiddleware.cs)

**Propósito.** Una entrada por petición con hora, método, ruta, estado y duración. Responde a las primeras preguntas de cualquier investigación: ¿llegó la petición?, ¿qué respondimos?, ¿cuánto tardó?, ¿desde cuándo falla?

**Cuándo usarlo.** Prácticamente siempre, en esta forma o en una integrada.

**Dónde.** Después del id de correlación, para que las entradas lo incluyan. *Fuera* de la gestión de excepciones, para ver el código de estado final.

**Petición y comportamiento**

```powershell
curl.exe http://localhost:5080/api/products
```

```text
HTTP GET /api/products responded 200 in 12.3 ms (started 2026-01-01T10:00:00.0000000+00:00)
```

**Detalles en los que fijarse**

- Los valores son *estructurados*: `{StatusCode}` es un campo que puedes consultar (`StatusCode >= 500`), no solo texto. Nunca construyas mensajes de log con interpolación de cadenas (`$"..."`), porque eso se pierde.
- No se registran cabeceras, cuerpos ni query strings. `Authorization` contiene credenciales, los cuerpos contienen contraseñas y las query strings, como `?token=...`, también pueden hacerlo. Las rutas pueden incluir además datos personales (`/users/jane@example.com`), así que diseña tus URLs teniéndolo en cuenta.
- `[LoggerMessage]` genera código eficiente para algo que se ejecuta en cada petición.

**Alternativa integrada.** `UseHttpLogging()` con `AddHttpLogging()` registra los campos que elijas y oculta el valor de las cabeceras que no estén en su lista de permitidas. Úsalo cuando necesites cabeceras o cuerpos, por ejemplo al diagnosticar un problema. [Documentación](https://learn.microsoft.com/aspnet/core/fundamentals/http-logging/)

## Gestión global de excepciones

[`GlobalExceptionHandlingMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/GlobalExceptionHandlingMiddleware.cs)

**Propósito.** Pase lo que pase, los clientes reciben un formato predecible, los logs reciben la excepción completa y no se filtra nada interno.

**Cuándo usarlo.** Para entender el mecanismo, o cuando necesites un control que el gestor integrado no da.

**Dónde.** Al principio. Una excepción viaja hacia fuera por las llamadas anidadas hasta que algo la captura; lo registrado *antes* de este middleware no queda protegido. Los tres componentes anteriores son sencillos a propósito.

```mermaid
flowchart LR
    L["Log de peticiones<br/>ve un 500"] --> E["Gestión de excepciones<br/>captura, registra y escribe el error"] --> R[Enrutamiento] --> C["Controlador<br/>lanza la excepción"]
    C -. excepción .-> R -. excepción .-> E
    E -. "respuesta normal (500)" .-> L
```

**Petición y respuesta**

```powershell
curl.exe -i "http://localhost:5080/api/diagnostics/error?kind=timeout"
```

```http
HTTP/1.1 504 Gateway Timeout
Content-Type: application/problem+json; charset=utf-8
Cache-Control: no-store

{"type":"https://tools.ietf.org/html/rfc9110#section-15.6.5","title":"Gateway Timeout","status":504,...}
```

**Detalles en los que fijarse**

- `when (!context.Response.HasStarted)`: cuando la respuesta ha empezado es tarde para cambiarla, así que la excepción continúa.
- Un cliente desconectado no es un error, y se registra como información. De lo contrario, tus alertas saltarían cada vez que alguien cierra una pestaña.
- `WriteProblemAsync` usa `IProblemDetailsService`, de modo que estos errores tienen los mismos campos que los de los controladores.
- [`ExceptionStatusCodeMapper`](../../src/MiddlewarePipeline.Api/Presentation/Diagnostics/ExceptionStatusCodeMapper.cs) es corto a propósito. «No encontrado» es un resultado esperado, así que `ProductsController` *devuelve* un 404 en vez de lanzar una excepción.

### Comparación con el gestor integrado

| | Este middleware | `UseExceptionHandler()` |
|---|---|---|
| Mantenimiento | Tuyo | De Microsoft |
| Métricas y diagnóstico | Lo que añadas | Incluidos |
| Estado según la excepción | `ExceptionStatusCodeMapper` | `StatusCodeSelector` |
| Lógica según el tipo de excepción | Añadir bloques `catch` | `IExceptionHandler` |
| Control total del flujo | Sí | Limitado |

**Recomendación:** usa el gestor integrado. Para casos especiales, añade un `IExceptionHandler`:

```csharp
public sealed class TimeoutExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not TimeoutException)
        {
            return ValueTask.FromResult(false); // No es nuestra: que lo intente el siguiente handler.
        }

        context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
        return problemDetails.TryWriteAsync(
            new ProblemDetailsContext { HttpContext = context, Exception = exception });
    }
}
```

```csharp
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TimeoutExceptionHandler>();
// ...
app.UseExceptionHandler();
```

Desde .NET 10, el middleware integrado no registra en el log las excepciones que un `IExceptionHandler` declara como gestionadas. Regístralas en tu handler, o cambia este comportamiento con `ExceptionHandlerOptions.SuppressDiagnosticsCallback`. Consulta el [aviso de cambio incompatible](https://learn.microsoft.com/dotnet/core/compatibility/aspnet-core/10/exception-handler-diagnostics-suppressed).

Para comparar aquí ambas versiones, define la variable y arranca la API:

```powershell
$env:ExceptionHandling__UseBuiltIn = "true"
```

Los códigos de estado son los mismos. La respuesta integrada no incluye `detail`, `instance` ni `exceptionType`.

## Medición de tiempos

[`RequestTimingMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestTimingMiddleware.cs)

**Propósito.** Encuentra endpoints lentos. El log de peticiones registra todas las duraciones con el mismo nivel; este middleware *avisa* cuando una supera un umbral y muestra el tiempo al cliente.

**Cuándo usarlo.** En aplicaciones pequeñas, o durante una investigación. Si tienes un sistema de monitorización, usa la métrica integrada `http.server.request.duration`, que da percentiles por ruta. Una media oculta esa petición de cada cien que tarda diez segundos.

**Dónde.** Cerca del principio. Solo mide lo que viene después.

**Petición y comportamiento**

```powershell
curl.exe -i "http://localhost:5080/api/diagnostics/slow?delayMs=800"
```

```http
HTTP/1.1 200 OK
X-Response-Time-Ms: 808.4
```

```text
warn: Slow request: GET /api/diagnostics/slow took 808.9 ms (threshold 500 ms)
```

**Configuración**

```json
"RequestTiming": { "SlowRequestThresholdMs": 500, "IncludeResponseHeader": true }
```

**Detalles en los que fijarse**

- `Stopwatch` usa un reloj monótono. Nunca restes dos valores de `DateTime.UtcNow` para medir tiempo: el reloj del sistema puede ajustarse entre medias.
- `Stopwatch.GetTimestamp()` evita crear un objeto por petición.
- La cabecera muestra el tiempo hasta que la respuesta *empezó*, porque se envía antes que el cuerpo. El log contiene el total.
- Los tiempos exactos pueden ayudar a un atacante: un inicio de sesión que tarda más con usuarios existentes revela quién tiene cuenta. Valora `IncludeResponseHeader: false` en APIs públicas.
- La cabecera estándar [`Server-Timing`](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Server-Timing) es una alternativa que las herramientas de desarrollo del navegador pueden mostrar.

## Modo de mantenimiento

[`MaintenanceModeMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/MaintenanceModeMiddleware.cs)

**Propósito.** Rechaza temporalmente las peticiones con 503, que dice a los clientes «ahora no, inténtalo después» en vez de mostrarles fallos aleatorios.

**Cuándo usarlo.** En ventanas cortas y planificadas, como una migración de base de datos incompatible con la versión en ejecución. Con despliegues blue-green o graduales quizá no lo necesites nunca. Un balanceador puede hacer lo mismo, incluso con la aplicación parada.

**Dónde.** Después de CORS, para que una aplicación de navegador pueda leer el 503. Antes de la autenticación, que a menudo necesita la base de datos que se está migrando.

**Pruébalo.** Con la API en marcha, pon `Maintenance:Enabled` a `true` en [`appsettings.json`](../../src/MiddlewarePipeline.Api/appsettings.json) y guarda. No hace falta reiniciar.

```powershell
curl.exe -i http://localhost:5080/api/products
```

```http
HTTP/1.1 503 Service Unavailable
Content-Type: application/problem+json; charset=utf-8
Cache-Control: no-store
Retry-After: 120

{"title":"Service temporarily unavailable","status":503,"detail":"The API is undergoing scheduled maintenance. Please try again shortly.",...}
```

`GET /health/live` sigue devolviendo 200 gracias a `BypassPaths`. De lo contrario, el orquestador creería que el proceso está roto y lo reiniciaría en plena migración. Acuérdate de volver a poner el valor a `false`.

**Detalles en los que fijarse**

- Implementa `IMiddleware` para recibir en el constructor `IOptionsSnapshot<T>`, que es scoped. Un middleware convencional podría usar `IOptionsMonitor<T>`, que es singleton, como hace el de medición de tiempos. Están los dos estilos para que puedas compararlos.
- Los archivos estáticos se siguen sirviendo, porque van antes en el pipeline. En esta API es inofensivo. Si la tuya aloja un frontend, quizá quieras lo contrario.
- Con varias instancias, cada una lee su propio archivo. Usa una fuente de configuración compartida para cambiarlas todas a la vez.

## Cabeceras de seguridad y de respuesta

[`RequestResponseHeaderMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs)

**Propósito.** Los navegadores tienen protecciones que solo funcionan si el servidor las pide. Estas cabeceras limitan el daño cuando falla otra cosa. No corrigen vulnerabilidades.

| Cabecera | Valor aquí | Protege de |
|---|---|---|
| `X-Content-Type-Options` | `nosniff` | Que el navegador ejecute un archivo de «texto» como script |
| `X-Frame-Options` | `DENY` | Clickjacking, en navegadores antiguos |
| `Referrer-Policy` | `strict-origin-when-cross-origin` | Filtrar URLs completas a otros sitios |
| `Content-Security-Policy` | Ver más abajo | XSS y, mediante `frame-ancestors`, clickjacking |

**Cuándo usarlo.** Si los navegadores pueden abrir tus respuestas. En una API que solo llaman otros servidores el beneficio es pequeño, pero el coste también.

**Dónde.** Antes de cualquier cosa que produzca una respuesta. Gracias a `OnStarting`, las cabeceras también sobreviven a la gestión de errores.

**Petición y respuesta**

```powershell
curl.exe -I http://localhost:5080/index.html
```

```http
HTTP/1.1 200 OK
Content-Type: text/html
X-Content-Type-Options: nosniff
X-Frame-Options: DENY
Referrer-Policy: strict-origin-when-cross-origin
Content-Security-Policy: default-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'
```

### Una Content-Security-Policy debe ajustarse a la aplicación

No hay una política que sirva para todos, porque describe lo que cargan *tus* páginas:

| Aplicación | Punto de partida razonable |
|---|---|
| API que solo devuelve JSON | `default-src 'none'; frame-ancestors 'none'` |
| Este proyecto: una página con su propia hoja de estilos | `default-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` |
| SPA que llama a otra API | La anterior, más `connect-src 'self' https://api.example.com` |
| Página con scripts en línea | La anterior, más un nonce: `script-src 'self' 'nonce-{random}'`, distinto en cada respuesta |

Si es demasiado estricta, la página se rompe. Si es demasiado laxa (`'unsafe-inline'`, `*`), protege de muy poco. Introduce la política primero con `Content-Security-Policy-Report-Only`: informa de las infracciones sin bloquear nada.

**No se incluyen, a propósito**

- `X-XSS-Protection`: obsoleta. Los navegadores eliminaron el filtro, que podía causar vulnerabilidades por sí mismo.
- `Public-Key-Pins` y `Expect-CT`: obsoletas.
- `Strict-Transport-Security`: ya la envía `UseHsts()`.

## Referencias

- [Write custom middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/write)
- [Factory-based middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/extensibility)
- [High-performance logging](https://learn.microsoft.com/dotnet/core/extensions/high-performance-logging)
- [ASP.NET Core metrics](https://learn.microsoft.com/aspnet/core/log-mon/metrics/built-in)
- [OWASP HTTP Headers Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html)
