# 05 - Orden del middleware

[English](../en/05-middleware-order.md) | **Español**

Anterior: [04 - Middleware propio](04-custom-middleware.md) | [README](../../README.es.md) | Siguiente: [06 - Ramas](06-branching-and-short-circuiting.md)

## Míralo en acción

Desde la carpeta `src`, arranca la API con los scopes de los logs ocultos, para seguir mejor la salida:

```powershell
$env:Logging__Console__FormatterOptions__IncludeScopes = "false"
```

```powershell
dotnet run --project MiddlewarePipeline.Api
```

Desde otra terminal:

```powershell
curl.exe http://localhost:5080/api/diagnostics/pipeline-order
```

```text
info: MiddlewarePipeline.Api.Presentation.Middleware.PipelineStepMiddleware[1401]
      [A] request in
info: MiddlewarePipeline.Api.Presentation.Middleware.PipelineStepMiddleware[1401]
      [B] request in
info: MiddlewarePipeline.Api.Presentation.Middleware.PipelineStepMiddleware[1401]
      [C] request in
info: MiddlewarePipeline.Api.Presentation.Controllers.DiagnosticsController[0]
      [Controller] action executing
info: MiddlewarePipeline.Api.Presentation.Middleware.PipelineStepMiddleware[1401]
      [C] response out
info: MiddlewarePipeline.Api.Presentation.Middleware.PipelineStepMiddleware[1401]
      [B] response out
info: MiddlewarePipeline.Api.Presentation.Middleware.PipelineStepMiddleware[1401]
      [A] response out
dbug: MiddlewarePipeline.Api.Presentation.Middleware.RequestTimingMiddleware[1102]
      GET /api/diagnostics/pipeline-order took 6.2 ms
info: MiddlewarePipeline.Api.Presentation.Middleware.RequestLoggingMiddleware[1001]
      HTTP GET /api/diagnostics/pipeline-order responded 200 in 6.2 ms (started ...)
```

Las dos últimas entradas son del middleware real de tiempos y de logs. Están registrados antes que A, así que terminan después.

El registro es de lo más normal:

```csharp
branch
    .UsePipelineStep("A")
    .UsePipelineStep("B")
    .UsePipelineStep("C")
```

Intercambia dos líneas y vuelve a ejecutarlo. Lo único que cambia es el orden.

## Dos preguntas deciden el orden

Para cada componente, pregúntate:

1. **¿Qué necesita?** Debe ir *después* de quien se lo proporcione.
2. **¿Qué protege u observa?** Debe ir *antes* de eso.

```mermaid
flowchart TD
    EH[Gestión de excepciones] -->|debe envolver| ALL[Todo lo que puede fallar]
    R[Enrutamiento] -->|proporciona el endpoint| CORS[CORS]
    R -->|proporciona el endpoint| RL[Limitación de peticiones]
    R -->|proporciona el endpoint| AZ[Autorización]
    AN[Autenticación] -->|proporciona el usuario| AZ
    AN -->|proporciona el usuario, si limitas por usuario| RL
    CORS -->|el navegador debe poder leer los errores| RL
    CORS --> AZ
    AZ -->|debe dar permiso antes de| OC[Caché de salida]
    AZ -->|debe dar permiso antes de| C[Controlador]
```

Las flechas son restricciones reales. Los componentes sin una flecha entre ellos pueden ir en cualquier orden.

## El razonamiento, paso a paso

El código está en [`Program.cs`](../../src/MiddlewarePipeline.Api/Program.cs).

**Observabilidad propia: id de correlación, logs, tiempos.** Son los más externos porque deben cubrir todas las peticiones, también las que fallan o las que responde un archivo estático. El id va primero porque los otros dos escriben en el log.

**Gestión de excepciones.** Lo antes posible. El log de peticiones va *fuera*, para ver una respuesta normal con estado 500. Si los intercambiaras, el log vería pasar una excepción, todavía sin código de estado. Las dos opciones son válidas si sabes cuál tienes.

**Cabeceras de seguridad.** Antes del primer componente que puede responder, que es la redirección a HTTPS.

**Redirección a HTTPS.** Antes de trabajar para una petición no segura.

**Archivos estáticos.** Antes del enrutamiento y la autenticación: una hoja de estilos no necesita endpoint ni usuario. Si tus archivos son privados, no debería servirlos este middleware.

**Enrutamiento.** A partir de aquí, todo puede usar `context.GetEndpoint()`.

**CORS.** Antes de todos los componentes que rechazan peticiones. Imagina que la autorización va antes y responde 401 sin cabeceras CORS. El navegador ocultaría la respuesta, informaría de un error de CORS y pasarías la tarde depurando lo que no es.

**Modo de mantenimiento.** Después de CORS por el mismo motivo. Antes de la autenticación, que puede depender de lo que se está manteniendo.

**Health checks.** Antes de la autenticación y la limitación, porque una sonda limitada parece una instancia caída.

**Autenticación, limitación, autorización.** La autenticación proporciona el usuario a las otras dos. Más abajo se trata la limitación.

**Descompresión de peticiones.** Después de la autorización: no descomprimas un cuerpo que vas a rechazar.

**Caché de salida.** Después de la autorización. Si fuera antes, se devolvería lo guardado sin comprobar quién lo pide.

**Endpoints de los controladores.** Siempre se ejecutan los últimos, escribas donde escribas `MapControllers()`. Ese método *registra* endpoints; no coloca un componente en esa línea.

## Cuando depende de ti

No hay una secuencia universal. Estas son las decisiones habituales:

| Decisión | Opción A | Opción B |
|---|---|---|
| Limitación y autenticación | **Después:** limitar por usuario o plan | **Antes:** limitar por IP, para proteger un inicio de sesión o una validación de tokens costosos |
| Log y gestión de excepciones | **Log fuera:** registra el estado final | **Log dentro:** registra la excepción original, pero no la respuesta que recibe el cliente |
| Log y archivos estáticos | **Antes:** registra todas las peticiones | **Después:** menos ruido, y ningún registro de archivos estáticos |
| Compresión y archivos estáticos | **Antes:** los comprime al vuelo | **Después:** si están precomprimidos o lo hace una CDN |
| Mantenimiento y archivos estáticos | **Después:** el frontend sigue cargando y puede mostrar un mensaje | **Antes:** se bloquea todo |
| Caché de salida y compresión | **Caché dentro (aquí):** guarda una copia sin comprimir y comprime en cada acierto | **Caché fuera:** guarda una copia por codificación. Debe variar según `Accept-Encoding` |

Puedes incluso usar dos limitadores: uno generoso por IP antes de la autenticación, en el gateway, y otro preciso por usuario después.

## Qué falla y qué aspecto tiene

Todos estos casos se han reproducido con .NET 10.

| Error | Síntoma |
|---|---|
| Gestión de excepciones registrada tarde | En Production, las excepciones de componentes anteriores acaban en respuestas 500 vacías |
| `UseAuthorization()` antes de `UseRouting()` | `InvalidOperationException: Endpoint ... contains authorization metadata, but a middleware was not found that supports authorization` |
| Falta `UseRateLimiter()` | Ningún error. El límite no existe |
| `app.Run(handler)` en el pipeline principal | Todas las peticiones reciben la respuesta de ese handler, también las de los controladores |
| `GetEndpoint()` antes de un `UseRouting()` explícito | `null` |

El caso de `app.Run(handler)` sorprende, porque ocurre aunque la línea esté *después* de `MapControllers()`:

```csharp
app.MapControllers();                                     // Registra endpoints, que se ejecutan al final.
app.Run(context => context.Response.WriteAsync("Hello")); // Responde antes de llegar a ese final.
app.Run();                                                // No tiene relación: esta sobrecarga arranca el servidor.
```

Si quieres una respuesta para las URLs sin coincidencia, usa `UseStatusCodePages()`, como este proyecto, o `MapFallbackToController()`.

## Ejercicio

Añades un middleware que rechaza las peticiones sin la cabecera `X-Tenant-Id` y guarda el inquilino (tenant) para usarlo después. Lo necesitan los controladores y también el limitador de peticiones, que cuenta por inquilino. Los clientes de navegador deben poder leer el rechazo. Los health checks no tienen inquilino. ¿Dónde va?

<details>
<summary>Respuesta</summary>

Después de CORS (los navegadores pueden leer el rechazo) y de los health checks (no se ven afectados), pero antes del limitador (que necesita el inquilino). Si el inquilino debe coincidir con el usuario autenticado, también va después de la autenticación. Es decir, entre los pasos 15 y 16 de `Program.cs`.

</details>

## Referencias

- [Middleware order](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/#middleware-order)
- [Routing concepts](https://learn.microsoft.com/aspnet/core/fundamentals/routing)
