# 06 - Ramas y cortocircuito

[English](../en/06-branching-and-short-circuiting.md) | **Español**

Anterior: [05 - Orden del middleware](05-middleware-order.md) | [README](../../README.es.md) | Siguiente: [07 - Casos de uso](07-real-world-use-cases.md)

Todas las demos están en [`PipelineDemoExtensions.cs`](../../src/MiddlewarePipeline.Api/Presentation/Extensions/PipelineDemoExtensions.cs). Enseñan cómo funciona el pipeline; no son una forma de definir una API. Los endpoints de este proyecto son controladores.

```mermaid
flowchart TD
    Q1{¿Debe continuar después la petición<br/>hacia los controladores?}
    Q1 -->|Sí| Q2{¿En todas las peticiones?}
    Q2 -->|Sí| Use
    Q2 -->|Solo en algunas| UseWhen
    Q1 -->|No| Q3{¿Cómo seleccionas<br/>las peticiones?}
    Q3 -->|Por prefijo de ruta| Map
    Q3 -->|Por otra condición| MapWhen
    Q3 -->|Todas las que llegan aquí| Run
```

## `Use`: encadenar

Añade un componente que recibe `next`.

```powershell
curl.exe http://localhost:5080/demos/use
```

```text
1. First Use, before next
2. Second Use, before next
3. Run, the end of the chain
4. Second Use, after next
5. First Use, after next
```

En el middleware en línea, llama a `next(context)` pasando el contexto. Una sobrecarga más antigua, con `next()`, crea más objetos por petición.

> La demo escribe en el cuerpo después de `next` solo para que se vea el orden. No lo hagas en un middleware real: corrompe el JSON y rompe las respuestas con `Content-Length`.

## `Run`: terminal

Añade un componente sin `next`. Lo que se registre después en el mismo pipeline no puede ejecutarse nunca.

```powershell
curl.exe http://localhost:5080/demos/run
```

```text
Handled by Run. The pipeline ends here.
```

Úsalo al final de una rama. En el pipeline principal respondería en lugar de todos tus controladores; consulta [05](05-middleware-order.md#qué-falla-y-qué-aspecto-tiene).

`app.Run(handler)` y `app.Run()` son métodos distintos. El segundo arranca la aplicación.

## `Map`: rama por ruta

Las peticiones cuya ruta empieza por el prefijo entran en un pipeline separado y no vuelven.

```powershell
curl.exe http://localhost:5080/demos/map/nested/x
```

```text
PathBase: /demos/map/nested
Path: /x
```

El prefijo pasa de `Path` a `PathBase`, y el resto se queda en `Path`. Se comparan segmentos completos: `/demos/mapping` no coincide con `/demos/map`. Si la rama no responde, el resultado es un 404, aunque exista un controlador para esa URL.

**Uso real.** Montar un componente independiente, como un exportador de métricas o un receptor de webhooks, con su propio middleware.

### `Map` frente a `MapControllers`

| | `app.Map("/path", branch => ...)` | `app.MapControllers()` |
|---|---|---|
| Trabaja con | El pipeline de middleware | El enrutamiento de endpoints |
| Crea | Una rama | Un endpoint por acción de controlador |
| Compara | Prefijos de ruta, en orden de registro | Plantillas de ruta completas, primero la mejor coincidencia |
| ¿Entiende métodos HTTP, `[Authorize]` y model binding? | No | Sí |

Hay un tercero: `app.Map("/path", handler)`, con una *función que gestiona la petición* en lugar de una rama, crea un endpoint de Minimal API. El compilador elige la sobrecarga según la lambda. Este proyecto no lo usa.

## `MapWhen`: rama por condición

Como `Map`, pero con cualquier condición sobre el `HttpContext`. Tampoco vuelve.

```powershell
curl.exe http://localhost:5080/api/branching -H "X-Demo-Branch: mapwhen"
```

```json
{"message":"Answered by the MapWhen branch. The controller did not run."}
```

Sin la cabecera, el controlador responde a esa misma URL.

**Uso real.** Tratar de otra forma las peticiones a un host o un puerto concretos, como un puerto interno de administración.

## `UseWhen`: middleware condicional

Añade middleware solo si se cumple la condición, y después continúa por el pipeline principal.

```powershell
curl.exe -i "http://localhost:5080/api/branching?useWhen=true"
```

```http
HTTP/1.1 200 OK
X-Demo-UseWhen: applied

{"message":"Answered by the controller."}
```

```mermaid
flowchart LR
    A[Pipeline principal] --> Q{Condición}
    Q -->|UseWhen: sí| B[Rama] --> C[Resto del pipeline principal]
    Q -->|no| C
    Q -.->|MapWhen: sí| D[Rama] -.-> E([Fin])
```

**Uso real.** Aplicar algo solo a `/api`. [`Program.cs`](../../src/MiddlewarePipeline.Api/Program.cs) lo usa para la caché de respuestas en una ruta y para la demo de A, B y C.

Una rama de `UseWhen` también puede hacer cortocircuito si no llama a `next`.

### Antes de añadir una condición

Si la condición es «para estos endpoints», los metadatos suelen ser mejores que comparar rutas, algo que deja de funcionar sin avisar cuando alguien cambia el nombre de una ruta:

```csharp
// Frágil
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/reports"), branch => /* ... */);

// Robusto: después de UseRouting(), pregunta al propio endpoint.
var isReport = context.GetEndpoint()?.Metadata.GetMetadata<ReportAttribute>() is not null;
```

Así funcionan `[Authorize]` y `[EnableRateLimiting]`.

## Cortocircuito

Cualquier componente puede terminar la petición si no llama a `next`.

```powershell
curl.exe "http://localhost:5080/api/diagnostics/pipeline-order?stopAt=B"
```

```text
[A] request in
[B] request in
[B] SHORT-CIRCUIT, next() is not called
[A] response out
```

| Componente | Hace cortocircuito cuando |
|---|---|
| Redirección a HTTPS | La petición usa HTTP |
| Archivos estáticos | El archivo existe |
| CORS | Es una petición preflight |
| Modo de mantenimiento | Está activo y la ruta no está exenta |
| Health checks | La ruta coincide |
| Limitación de peticiones | Se supera el límite |
| Autorización | Se deniega el acceso |
| Caché de salida | Hay una entrada válida |

**Cuando lo hagas tú:**

- Asigna un código de estado. Si no, el cliente recibe un 200 vacío.
- No escribas en la respuesta *y* llames a `next`. O respondes o dejas pasar la petición.
- Recuerda que los componentes anteriores al tuyo siguen ejecutando su parte posterior, mientras que los siguientes no se ejecutan en absoluto: no pueden registrar logs ni añadir cabeceras.

## Referencias

- [Branch the middleware pipeline](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/#branch-the-middleware-pipeline)
