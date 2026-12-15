# 02 - Ciclo de vida de la petición y la respuesta

[English](../en/02-request-response-lifecycle.md) | **Español**

Anterior: [01 - Fundamentos](01-middleware-fundamentals.md) | [README](../../README.es.md) | Siguiente: [03 - Middleware integrado](03-built-in-middleware.md)

## Una petición, paso a paso

`GET /api/products/1` en este proyecto:

```mermaid
sequenceDiagram
    participant K as Kestrel
    participant M as Middleware externo (1-10)
    participant R as Enrutamiento (11)
    participant P as Políticas: CORS, autenticación... (12-20)
    participant MVC as MVC (filtros, binding)
    participant A as ProductsController

    K->>M: HttpContext creado, scope de DI disponible
    M->>R: next(context)
    Note over R: SetEndpoint(GetById)
    R->>P: next(context)
    Note over P: Lee los metadatos con GetEndpoint()
    P->>MVC: Ejecución del endpoint
    Note over MVC: Asigna id = 1, ejecuta los filtros
    MVC->>A: GetById(1)
    A-->>MVC: ProductResponse
    Note over MVC: Serializa a JSON
    MVC-->>K: Primer byte: se ejecutan los callbacks OnStarting y se envían las cabeceras
    MVC-->>P: retorna
    P-->>R: retorna
    R-->>M: retorna
    Note over M: Registra estado y duración
    M-->>K: Petición terminada, se liberan los servicios scoped
```

1. **Kestrel** interpreta la petición HTTP y crea el `HttpContext`.
2. **El middleware externo** se ejecuta. Nada de él sabe qué controlador atenderá la petición.
3. **El enrutamiento** busca la URL y guarda el endpoint en el contexto. Todavía no se ejecuta nada.
4. **El middleware de políticas** lee los metadatos del endpoint y puede rechazar la petición.
5. **MVC** asigna los parámetros, valida el modelo, ejecuta los filtros y llama a la acción.
6. **El resultado se serializa** en el cuerpo de la respuesta.
7. **El control vuelve** por el middleware en orden inverso.
8. **Se liberan los servicios scoped.**

## Los filtros se ejecutan dentro del endpoint

MVC tiene su propio pipeline de filtros, más pequeño. Está anidado en el último paso del pipeline de middleware:

```mermaid
flowchart LR
    MW[Middleware] --> EP
    subgraph EP[Endpoint del controlador]
        direction LR
        AF[Filtros de autorización] --> RF[Filtros de recursos] --> MB[Model binding] --> ACF[Filtros de acción] --> ACT[Acción] --> RES[Filtros de resultado]
    end
```

Por eso un filtro de excepciones nunca ve una excepción lanzada por un middleware. El middleware de excepciones ve las dos clases.

## El punto de no retorno: `HasStarted`

El código de estado y las cabeceras se envían junto con el primer byte del cuerpo. A partir de ese momento `Response.HasStarted` es `true`, y cambiarlos lanza una `InvalidOperationException`.

```mermaid
stateDiagram-v2
    state "Abierta" as Open
    state "Iniciada" as Started
    state "Completada" as Completed
    [*] --> Open: Llega la petición
    Open --> Open: Cambiar estado y cabeceras
    Open --> Started: Primer byte del cuerpo
    note left of Started
        Los callbacks OnStarting se
        ejecutan justo antes
    end note
    Started --> Started: Escribir más cuerpo
    Started --> Completed: Termina el pipeline
    Completed --> [*]: Callbacks OnCompleted
```

| Quieres | Hazlo |
|---|---|
| Añadir una cabecera que no depende del resultado | Antes de `next`, o en `OnStarting` |
| Añadir una cabecera que depende del resultado (duración, estado) | En `Response.OnStarting` |
| Que una cabecera sobreviva a la gestión de errores, que limpia la respuesta | En `Response.OnStarting` |
| Leer el código de estado final | Después de `await next(context)` |
| Hacer algo cuando la respuesta ya se ha enviado | En `Response.OnCompleted` |

Los callbacks de `OnStarting` se ejecutan en orden inverso al de registro. Puedes verlo en las respuestas de este proyecto: `X-Correlation-ID`, registrada la primera, es la última cabecera.

### Por qué el id de correlación usa `OnStarting`

Dos situaciones rompen la solución más simple, que sería añadir la cabecera antes de llamar a `next`:

- **Errores.** Los gestores de excepciones llaman a `Response.Clear()`, que también borra las cabeceras. Perderían el id las respuestas de error, justo donde más importa.
- **Respuestas en caché.** Una caché guarda las cabeceras junto con el cuerpo. Al reproducirlas devolvería el id de la petición *original*. `OnStarting` se ejecuta después y lo sobrescribe.

El test `Caching_ReplaysTheBody_ButNotTheCorrelationId` comprueba el segundo caso.

### Excepciones cuando la respuesta ya ha empezado

Si se produce una excepción con medio cuerpo enviado, el cliente ya ha recibido `200 OK`. Ningún gestor puede convertirlo en un 500. Tanto el integrado como [`GlobalExceptionHandlingMiddleware`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/GlobalExceptionHandlingMiddleware.cs) dejan que la excepción continúe. Kestrel aborta entonces la conexión, para que el cliente sepa al menos que la respuesta está incompleta.

## Cuando el cliente se desconecta

`HttpContext.RequestAborted` se cancela si el cliente se va. MVC pasa ese token a cualquier parámetro `CancellationToken`:

```csharp
[HttpGet("slow")]
public async Task<ActionResult<SlowResponse>> Slow(int delayMs = 800, CancellationToken cancellationToken = default)
{
    await Task.Delay(delayMs, cancellationToken);
    // ...
}
```

Pruébalo. Con `--max-time`, curl abandona al cabo de medio segundo:

```powershell
curl.exe --max-time 0.5 "http://localhost:5080/api/diagnostics/slow?delayMs=5000"
```

```text
The client disconnected before the response was ready
HTTP GET /api/diagnostics/slow responded 499 in 502.3 ms (...)
```

El trabajo se detiene a los 0,5 segundos en lugar de a los 5. Sin el token, el servidor terminaría una respuesta que nadie recibe.

Pasa el token solo a trabajo que no sirva de nada sin la respuesta. Si ya has cobrado una tarjeta, guardar el pedido no debe cancelarse.

## Leer el cuerpo de la petición

El cuerpo es un stream que solo se puede leer **una vez**. Un middleware que lo lee no deja nada para el model binding. Si no puedes evitarlo:

```csharp
context.Request.EnableBuffering();           // Guarda una copia, en disco si es grande.

using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
var body = await reader.ReadToEndAsync(context.RequestAborted);

context.Request.Body.Position = 0;           // Rebobina para quien venga después.
```

Cuesta memoria y tiempo en cada petición, y el contenido suele ser sensible. Un caso legítimo es comprobar la firma de un webhook, que se calcula sobre los bytes originales. Limítalo a esa ruta.

## Referencias

- [Request and response operations](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/request-response)
- [Filters in ASP.NET Core](https://learn.microsoft.com/aspnet/core/mvc/controllers/filters)
- [ASP.NET Core best practices](https://learn.microsoft.com/aspnet/core/fundamentals/best-practices)
