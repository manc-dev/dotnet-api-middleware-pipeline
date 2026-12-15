# Pipeline de middleware de ASP.NET Core

[English](README.md) | **Español**

Una Web API ejecutable en .NET 10 para aprender cómo funciona el pipeline HTTP de ASP.NET Core: qué es un middleware, en qué orden se ejecuta, cómo escribir los tuyos y cuándo *no* hacerlo.

Todo lo que se explica aquí existe en el código, se puede llamar por HTTP y está cubierto por tests de integración. Todos los endpoints de la API son controladores; no hay Minimal APIs.

Desde la carpeta `src`:

```powershell
dotnet run --project MiddlewarePipeline.Api
```

Después abre <http://localhost:5080/> para ver un índice de todos los endpoints y lo que demuestra cada uno.

> El código, sus comentarios y los mensajes de la API están en inglés. Por eso las respuestas y los logs que verás en esta documentación también lo están.

## Contenido

1. [Qué vas a aprender](#qué-vas-a-aprender)
2. [Requisitos previos](#requisitos-previos)
3. [Tecnologías](#tecnologías)
4. [Clonar y ejecutar](#clonar-y-ejecutar)
5. [Estructura del proyecto](#estructura-del-proyecto)
6. [¿Qué es un middleware?](#qué-es-un-middleware)
7. [Cómo funciona el pipeline](#cómo-funciona-el-pipeline)
8. [Flujo de la petición y la respuesta](#flujo-de-la-petición-y-la-respuesta)
9. [Orden de ejecución](#orden-de-ejecución)
10. [Cortocircuito](#cortocircuito)
11. [Use, Run y Map](#use-run-y-map)
12. [Middleware integrado](#middleware-integrado)
13. [Middleware propio](#middleware-propio)
14. [Middleware convencional frente a IMiddleware](#middleware-convencional-frente-a-imiddleware)
15. [Inyección de dependencias en el middleware](#inyección-de-dependencias-en-el-middleware)
16. [Gestión de excepciones](#gestión-de-excepciones)
17. [Registro y métodos de extensión](#registro-y-métodos-de-extensión)
18. [Casos de uso reales](#casos-de-uso-reales)
19. [Errores comunes y buenas prácticas](#errores-comunes-y-buenas-prácticas)
20. [Tests](#tests)
21. [Referencias](#referencias)

## Qué vas a aprender

- Seguir una petición por el pipeline, de ida y de vuelta, y predecir en qué orden se ejecuta el código.
- Elegir entre `Use`, `Run`, `Map`, `MapWhen` y `UseWhen`.
- Colocar bien el middleware integrado y explicar *por qué* va ahí.
- Escribir middleware convencional y basado en factoría (`IMiddleware`) con los ciclos de vida correctos.
- Reconocer cuándo un filtro, los metadatos del endpoint o un servicio son mejor herramienta que un middleware.

Necesitas conocer C# básico y haber visto antes un controlador. No hace falta saber nada de middleware.

### Guías detalladas

Este README cubre todo el tema. Cada guía profundiza en una parte:

| Guía | Léela para |
|---|---|
| [01 - Fundamentos](docs/es/01-middleware-fundamentals.md) | Entender `RequestDelegate`, el encadenamiento y `HttpContext` |
| [02 - Ciclo de vida de la petición](docs/es/02-request-response-lifecycle.md) | Seguir una petición paso a paso y saber cuándo se envían las cabeceras |
| [03 - Middleware integrado](docs/es/03-built-in-middleware.md) | Consultar opciones, ubicación y errores de cada middleware integrado |
| [04 - Middleware propio](docs/es/04-custom-middleware.md) | Ver cómo funcionan las seis clases de middleware del proyecto |
| [05 - Orden del middleware](docs/es/05-middleware-order.md) | Conocer las razones del orden y qué falla cuando está mal |
| [06 - Ramas y cortocircuito](docs/es/06-branching-and-short-circuiting.md) | Dividir el pipeline por ruta o por condición |
| [07 - Casos de uso reales](docs/es/07-real-world-use-cases.md) | Decidir si un middleware es la solución adecuada |
| [08 - Buenas prácticas](docs/es/08-best-practices.md) | Revisar tu propio middleware con una lista de comprobación |

## Requisitos previos

- El [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). También sirve un SDK más reciente si tienes instalado el runtime de ASP.NET Core 10. Compruébalo con `dotnet --list-sdks` y `dotnet --list-runtimes`. Ejecuta los comandos desde `src`: la CLI de .NET busca `global.json` en la carpeta actual y en las superiores, así que lo ignora si los ejecutas desde la raíz.
- Cualquier editor: Visual Studio, VS Code o Rider.
- Un cliente HTTP: [`examples/requests.http`](examples/requests.http) (funciona dentro de esos editores) o `curl`.

## Tecnologías

| Tecnología | Para qué se usa |
|---|---|
| .NET 10 (`net10.0`), C# 14 | Runtime y lenguaje |
| Controladores de ASP.NET Core | Todos los endpoints de la API |
| Framework compartido de ASP.NET Core | Todo el middleware integrado. La API no depende de ningún paquete NuGet |
| xUnit, `WebApplicationFactory` | Tests de integración que ejecutan el pipeline real en memoria |

## Clonar y ejecutar

```powershell
git clone https://github.com/manc-dev/dotnet-api-middleware-pipeline.git
```

```powershell
cd dotnet-api-middleware-pipeline/src
```

```powershell
dotnet run --project MiddlewarePipeline.Api
```

La API escucha en `http://localhost:5080`. En otra terminal:

```powershell
curl.exe -i http://localhost:5080/api/products
```

> En Windows PowerShell, `curl` es un alias de otro comando, así que escribe `curl.exe`. En macOS, Linux o PowerShell 7 basta con `curl`.

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Content-Type-Options: nosniff
X-Frame-Options: DENY
Referrer-Policy: strict-origin-when-cross-origin
Content-Security-Policy: default-src 'self'; object-src 'none'; ...
X-Response-Time-Ms: 38.9
X-Correlation-ID: d2700dac-bb59-4306-9140-0f258426bf08

[{"id":1,"name":"Mechanical keyboard","price":89.90}, ...]
```

[`ProductsController`](src/MiddlewarePipeline.Api/Presentation/Controllers/ProductsController.cs) no añade ninguna de esas cabeceras adicionales. Lo hace el middleware que lo rodea.

**Con HTTPS.** Confía una vez en el certificado de desarrollo con `dotnet dev-certs https --trust` y ejecuta:

```powershell
dotnet run --project MiddlewarePipeline.Api --launch-profile https
```

La API escucha entonces también en `https://localhost:7080`, y las peticiones a la dirección HTTP se redirigen allí con un 307. Con el perfil por defecto no hay puerto HTTPS, así que verás un aviso inofensivo: `Failed to determine the https port for redirect`.

**Menos texto en los logs.** Cada entrada de la consola incluye sus scopes (id de traza, id de correlación...). Para ocultarlos, por ejemplo mientras sigues el orden de ejecución:

```powershell
$env:Logging__Console__FormatterOptions__IncludeScopes = "false"
```

## Estructura del proyecto

```text
├── .github/workflows/ci.yml        Compila y prueba cada cambio en main
├── docs/                           Las guías detalladas, en inglés (en) y español (es)
├── examples/                       Peticiones HTTP listas para enviar
└── src/                            Ejecuta aquí los comandos de dotnet
    ├── MiddlewarePipeline.slnx
    ├── global.json
    ├── MiddlewarePipeline.Api/
    │   ├── Program.cs              El pipeline, con un comentario en cada paso. Empieza aquí
    │   ├── Domain/                 El producto y sus reglas
    │   ├── Application/            Casos de uso y las interfaces que necesitan
    │   ├── Infrastructure/         Repositorio en memoria, health check
    │   ├── Presentation/           Todo lo que sabe de HTTP
    │   │   ├── Controllers/        Endpoints que hacen visible el comportamiento del middleware
    │   │   ├── Middleware/         Las clases de middleware propias
    │   │   ├── Extensions/         Métodos Use...() y las demos de ramas
    │   │   ├── Authentication/     Un esquema sencillo de API key para probar 401 y 403
    │   │   ├── Contracts/          DTOs de petición y respuesta
    │   │   ├── Diagnostics/        Conversión de excepciones, traza del pipeline
    │   │   └── Options/            Configuración tipada
    │   └── wwwroot/                Archivos para el middleware de archivos estáticos
    └── MiddlewarePipeline.Api.Tests/
```

### Capas

Las dependencias apuntan hacia dentro. Las capas internas no saben nada de HTTP, controladores ni middleware:

```mermaid
flowchart LR
    P[Presentation<br/>controladores, middleware] --> A[Application<br/>casos de uso]
    P --> D[Domain<br/>entidades]
    I[Infrastructure<br/>repositorio, health check] --> A
    I --> D
    A --> D
```

El middleware pertenece a **Presentation**, porque trabaja con `HttpContext`. `Program.cs` es la raíz de composición: el único sitio que conoce todas las capas, para poder conectarlas.

Las capas son carpetas de un mismo proyecto, suficiente para una aplicación de este tamaño. El compilador no obliga a respetar las flechas, por lo que un sistema más grande usaría un proyecto por capa.

## ¿Qué es un middleware?

Un middleware es un componente que gestiona cada petición HTTP que pasa por él. Puede:

1. Hacer algo **antes** de que se ejecute el resto de la aplicación.
2. Decidir **si** el resto llega a ejecutarse.
3. Hacer algo **después** de que se haya ejecutado.

```csharp
app.Use(async (context, next) =>
{
    // 1. A la ida: consulta context.Request.
    await next(context);   // 2. Aquí se ejecuta todo lo registrado después de este componente.
    // 3. A la vuelta: ya se conoce context.Response.StatusCode.
});
```

**Por qué existe.** Los logs, la gestión de errores, las cabeceras de seguridad y la autenticación afectan a todos los endpoints. Repetirlos en cada acción es tedioso, y una acción olvidada es un error. El middleware reúne cada una de estas *preocupaciones transversales* en un solo sitio.

**Cuándo usarlo.** Cuando la lógica depende solo de HTTP (método, ruta, cabeceras, estado) y afecta a muchos endpoints. Si depende de tus reglas de negocio o de los argumentos de la acción, su sitio es otro; consulta los [casos de uso reales](#casos-de-uso-reales).

Más en [01 - Fundamentos](docs/es/01-middleware-fundamentals.md).

## Cómo funciona el pipeline

En el fondo, un middleware es una función de este tipo:

```csharp
public delegate Task RequestDelegate(HttpContext context);
```

Al arrancar, ASP.NET Core enlaza todos los componentes registrados, del último al primero. Cada uno recibe el siguiente como `next`, así que el resultado es un conjunto de llamadas anidadas y no una lista plana:

```mermaid
flowchart LR
    Client([Cliente]) <--> A
    subgraph A[Middleware A]
        subgraph B[Middleware B]
            subgraph C[Middleware C]
                E[[Acción del controlador]]
            end
        end
    end
```

Dos consecuencias explican casi todo lo que verás:

- La cadena se construye **una vez**, al arrancar, y se reutiliza en todas las peticiones. Por eso una clase de middleware suele ser una única instancia compartida.
- El componente registrado primero es el más externo: es el **primero** en ver la petición y el **último** en ver la respuesta.

## Flujo de la petición y la respuesta

```mermaid
sequenceDiagram
    participant Client as Cliente
    participant Outer as Correlación, logs, tiempos
    participant Ex as Gestión de excepciones
    participant Routing as Enrutamiento
    participant Auth as Autenticación y autorización
    participant Action as Acción del controlador

    Client->>Outer: GET /api/products
    Outer->>Ex: next()
    Ex->>Routing: next()
    Note over Routing: Selecciona el endpoint
    Routing->>Auth: next()
    Note over Auth: Lee [Authorize] del endpoint
    Auth->>Action: next()
    Action-->>Auth: Escribe la respuesta
    Auth-->>Routing: retorna
    Routing-->>Ex: retorna
    Ex-->>Outer: retorna
    Note over Outer: Ya se conocen estado y duración: se registran
    Outer-->>Client: 200 OK
```

El enrutamiento tiene dos partes: `UseRouting()` solo *selecciona* el endpoint, que se *ejecuta* al final del todo. El middleware situado en medio puede actuar sobre el endpoint elegido antes de que se ejecute. Así funcionan la autorización, CORS y la limitación de peticiones.

**Las cabeceras se envían con el primer byte del cuerpo.** A partir de ahí no se pueden cambiar ni las cabeceras ni el código de estado. Como el cuerpo suele estar ya escrito cuando retorna `await next(context)`, este middleware está mal:

```csharp
app.Use(async (context, next) =>
{
    await next(context);
    context.Response.Headers["X-Late"] = "value"; // Lanza una excepción si la respuesta ya ha empezado.
});
```

Registra en su lugar un callback, que se ejecuta justo antes de enviar las cabeceras:

```csharp
context.Response.OnStarting(() =>
{
    context.Response.Headers["X-On-Time"] = "value";
    return Task.CompletedTask;
});
```

Más en [02 - Ciclo de vida de la petición](docs/es/02-request-response-lifecycle.md).

## Orden de ejecución

Esta es la sección más importante. Llama al endpoint de la demo y observa la consola:

```powershell
curl.exe http://localhost:5080/api/diagnostics/pipeline-order
```

Tres instancias de [`PipelineStepMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/PipelineStepMiddleware.cs) rodean al controlador (se omite el resto de la salida):

```text
[A] request in
[B] request in
[C] request in
[Controller] action executing
[C] response out
[B] response out
[A] response out
```

El primero en entrar es el último en salir. El orden importa porque cada componente depende de lo que se ha ejecutado antes, y solo puede influir en lo que se ejecuta después.

Este es el pipeline del proyecto, definido en [`Program.cs`](src/MiddlewarePipeline.Api/Program.cs):

| # | Middleware | Por qué aquí |
|---|---|---|
| 1 | Id de correlación | Todas las entradas de log posteriores deben llevar el id |
| 2 | Log de peticiones | Fuera de la gestión de excepciones, para registrar el estado final (500) |
| 3 | Medición de tiempos | Solo mide lo que viene después |
| 4 | Gestión de excepciones | Solo captura lo que viene después |
| 5 | Páginas de código de estado | Añade un cuerpo a los errores vacíos, como un 404 |
| 6 | Cabeceras de seguridad | Antes de cualquier cosa que pueda responder |
| 7-8 | HSTS, redirección a HTTPS | Antes de trabajar sobre una conexión no segura |
| 9 | Compresión de respuestas | Antes de quien escriba el cuerpo |
| 10 | Archivos estáticos | Los archivos públicos se saltan todo lo siguiente |
| 11 | Enrutamiento | Selecciona el endpoint que examinan los pasos siguientes |
| 12 | CORS | Antes de lo que rechaza peticiones, para que el navegador pueda leer el error |
| 13 | Modo de mantenimiento | Antes de los sistemas que pueden no estar disponibles |
| 14 | Health checks | Antes de la autenticación y de los límites: las sondas no los necesitan |
| 15 | Autenticación | Establece quién llama |
| 16 | Limitación de peticiones | Después de la autenticación, porque cuenta por usuario |
| 17 | Autorización | Necesita tanto el usuario como el endpoint |
| 18 | Descompresión de peticiones | No gasta CPU en cuerpos de quien no tiene acceso |
| 19-20 | Caché | Nunca debe servir datos a quien no puede verlos |
| 21 | Demos didácticas | Solo actúan en sus propias rutas |
| 22 | Controladores | Se ejecutan los últimos |

**No es una secuencia universal.** Imagina que limitas por dirección IP para proteger una autenticación costosa: entonces la limitación va *antes* de la autenticación. Parte de lo que cada componente necesita saber y de lo que debe proteger. [05 - Orden del middleware](docs/es/05-middleware-order.md) analiza estas decisiones.

## Cortocircuito

Un middleware que no llama a `next` termina la petición en ese punto. Pídeselo a B:

```powershell
curl.exe "http://localhost:5080/api/diagnostics/pipeline-order?stopAt=B"
```

```text
[A] request in
[B] request in
[B] SHORT-CIRCUIT, next() is not called
[A] response out
```

C y el controlador no se han ejecutado. A sí ha terminado, porque estaba esperando en su propio `await next(context)`.

Es algo normal y útil. Lo hacen los archivos estáticos, las peticiones preflight de CORS, la limitación de peticiones, la caché de salida y el modo de mantenimiento. Ahorra trabajo y garantiza que las peticiones rechazadas no lleguen a tu código.

## Use, Run y Map

| Método | Qué hace | ¿Vuelve al pipeline principal? | Pruébalo |
|---|---|---|---|
| `Use` | Añade un componente que puede llamar a `next` | Es el pipeline principal | `GET /demos/use` |
| `Run` | Añade un componente **terminal**; no hay `next` | No | `GET /demos/run` |
| `Map` | Crea una rama por prefijo de ruta | No | `GET /demos/map/nested` |
| `MapWhen` | Crea una rama por cualquier condición | No | `GET /api/branching` con `X-Demo-Branch: mapwhen` |
| `UseWhen` | Añade componentes según una condición | **Sí**, salvo que la rama haga cortocircuito | `GET /api/branching?useWhen=true` |

```csharp
app.Map("/demos/map", branch =>
{
    branch.Map("/nested", nested => nested.Run(WritePathsAsync));
    branch.Run(WritePathsAsync);
});
```

`GET /demos/use` escribe una línea en cada etapa, así que la propia respuesta muestra el anidamiento:

```text
1. First Use, before next
2. Second Use, before next
3. Run, the end of the chain
4. Second Use, after next
5. First Use, after next
```

> **`Map` no es `MapControllers`.** `app.Map("/path", branch => ...)` divide el *pipeline de middleware*. `app.MapControllers()` registra las acciones de los controladores como *endpoints* del enrutamiento. Se parecen en el nombre, pero hacen cosas distintas.

El código está en [`PipelineDemoExtensions.cs`](src/MiddlewarePipeline.Api/Presentation/Extensions/PipelineDemoExtensions.cs) y la explicación en [06 - Ramas y cortocircuito](docs/es/06-branching-and-short-circuiting.md).

## Middleware integrado

Mira aquí antes de escribir el tuyo. «Opcional» significa: añádelo solo cuando tengas el problema que resuelve.

| Middleware | Propósito | ¿Hace falta? | En este proyecto |
|---|---|---|---|
| `UseExceptionHandler` | Respuestas de error para excepciones no controladas | Siempre (o un equivalente) | `ExceptionHandling:UseBuiltIn` |
| `UseHttpsRedirection` | Redirige de HTTP a HTTPS | Salvo que lo haga un proxy o la API solo escuche en HTTPS | Perfil `https` |
| `UseHsts` | Indica al navegador que use siempre HTTPS | Sitios en producción que se abren en navegadores | Fuera de Development |
| `UseStaticFiles` | Sirve archivos de `wwwroot` | Opcional | `GET /index.html` |
| `UseRouting` | Selecciona el endpoint | Se añade solo; aquí es explícito para controlar su posición | Sí |
| `UseCors` | Permite que otros orígenes llamen a la API desde un navegador | Si hay un frontend en otro origen | `http://localhost:5173` |
| `UseAuthentication` | Identifica a quien llama | Si la API no es pública | `GET /api/secure/profile` |
| `UseAuthorization` | Decide qué puede hacer | Junto con la autenticación | `GET /api/secure/admin` |
| `UseRateLimiter` | Limita las peticiones por cliente | Recomendable en APIs públicas | `GET /api/diagnostics/rate-limited` |
| `UseOutputCache` | Caché de respuestas controlada por el servidor | Opcional | `GET /api/caching/output` |
| `UseResponseCaching` | Caché guiada por cabeceras HTTP | Opcional; elige esta *o* la de salida | `GET /api/caching/response` |
| `UseResponseCompression` | Comprime las respuestas | Si no lo hace un proxy | `GET /api/products` |
| `UseRequestDecompression` | Acepta cuerpos de petición comprimidos | Si los clientes envían cuerpos grandes | `POST /api/products` |
| `UseHealthChecks` | Informa del estado a los balanceadores | Servicios desplegados | `GET /health/live`, `GET /health/ready` |

Una petición sin credenciales, y otra con permisos insuficientes:

```powershell
curl.exe -i http://localhost:5080/api/secure/admin
```

```powershell
curl.exe -i http://localhost:5080/api/secure/admin -H "X-Api-Key: demo-reader-key"
```

La primera devuelve **401** («no sé quién eres») y la segunda **403** («sé quién eres, y no puedes hacer esto»). Con `demo-admin-key` obtienes un 200. Estas claves solo existen en `appsettings.Development.json` y no son secretos.

[03 - Middleware integrado](docs/es/03-built-in-middleware.md) explica el registro, las opciones, la ubicación y los errores comunes de cada uno.

## Middleware propio

Una clase de middleware convencional necesita un constructor que reciba `RequestDelegate` y un método llamado `InvokeAsync`:

```csharp
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = GetOrCreateCorrelationId(context.Request);

        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Correlation-ID"] = correlationId;
            return Task.CompletedTask;
        });

        using (logger.BeginScope("CorrelationId:{CorrelationId}", correlationId))
        {
            await next(context);
        }
    }
}
```

| Middleware | Propósito | Pruébalo | Alternativa integrada |
|---|---|---|---|
| [`CorrelationIdMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/CorrelationIdMiddleware.cs) | Un id por petición, entre servicios | `GET /api/diagnostics/correlation-id` | Contexto de traza del W3C, con OpenTelemetry |
| [`RequestLoggingMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/RequestLoggingMiddleware.cs) | Una entrada de log por petición | Cualquier petición | `UseHttpLogging()` |
| [`RequestTimingMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/RequestTimingMiddleware.cs) | Detecta peticiones lentas | `GET /api/diagnostics/slow?delayMs=800` | Métrica `http.server.request.duration` |
| [`GlobalExceptionHandlingMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/GlobalExceptionHandlingMiddleware.cs) | Respuestas de error coherentes | `GET /api/diagnostics/error` | `UseExceptionHandler()` |
| [`RequestResponseHeaderMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs) | Cabeceras de seguridad | `GET /index.html` | Ninguna (solo HSTS) |
| [`MaintenanceModeMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/MaintenanceModeMiddleware.cs) | 503 durante el mantenimiento | Pon `Maintenance:Enabled` a `true` | Ninguna |

[04 - Middleware propio](docs/es/04-custom-middleware.md) describe el propósito, la ubicación, la petición y la respuesta esperada de cada uno.

## Middleware convencional frente a IMiddleware

| | Convencional | `IMiddleware` |
|---|---|---|
| Contrato | Por convención: un `InvokeAsync(HttpContext, ...)` público | El compilador exige la interfaz |
| Se crea | Una vez, al arrancar | En cada petición, por el contenedor |
| ¿Hay que registrar la clase? | No | **Sí**, como scoped o transient |
| `next` | Parámetro del constructor | Parámetro de `InvokeAsync` |
| Servicios scoped | Como parámetros de `InvokeAsync` | En el constructor |
| Argumentos de `UseMiddleware<T>(args)` | Admitidos | No admitidos |

**¿Cuál elegir?** El convencional por defecto: es el que más usa el propio framework y no crea objetos por petición. Elige `IMiddleware` cuando tengas varias dependencias scoped y la inyección por constructor quede más clara.

`MaintenanceModeMiddleware` usa `IMiddleware` para poder recibir en el constructor `IOptionsSnapshot<T>`, que es scoped:

```csharp
builder.Services.AddScoped<MaintenanceModeMiddleware>(); // Sin esto, todas las peticiones fallan con un 500.
```

## Inyección de dependencias en el middleware

Un middleware convencional vive tanto como la aplicación. Un servicio scoped, como un `DbContext` de EF Core, vive durante una petición. Si pones el segundo en el constructor del primero, todas las peticiones acaban compartiendo una instancia: es una *dependencia cautiva*.

```csharp
// MAL: un DbContext compartido por todas las peticiones, al mismo tiempo.
public sealed class AuditMiddleware(RequestDelegate next, AppDbContext db) { /* ... */ }

// BIEN: se resuelve desde el scope de la petición actual.
public sealed class AuditMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        await next(context);
    }
}
```

En Development, la versión incorrecta falla al arrancar con `Cannot resolve scoped service ... from root provider`. En **Production esa comprobación está desactivada por defecto** y la aplicación arranca, así que el error aparece como fallos de concurrencia aleatorios. Ejecuta tu código en Development, o en un test, antes de desplegarlo.

[`PipelineStepMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/PipelineStepMiddleware.cs) muestra la versión correcta: comparte un `PipelineTrace` scoped con el controlador.

## Gestión de excepciones

Un `try/catch` alrededor de `next` captura todo lo que se ejecuta después. Por eso la gestión de excepciones va al principio: lo que esté antes no queda protegido.

```powershell
curl.exe -i http://localhost:5080/api/diagnostics/error
```

```http
HTTP/1.1 500 Internal Server Error
Content-Type: application/problem+json; charset=utf-8
Cache-Control: no-store
X-Correlation-ID: 78784201-82a6-4297-9ce6-816ba474de21

{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.6.1",
  "title": "An error occurred while processing your request.",
  "status": 500,
  "detail": "Simulated failure: could not connect to db.internal:5432.",
  "instance": "/api/diagnostics/error",
  "traceId": "00-6cc234d72e2547535fa6868a3c4b2b4c-14d933c07b217663-00",
  "correlationId": "78784201-82a6-4297-9ce6-816ba474de21",
  "exceptionType": "System.InvalidOperationException"
}
```

El formato es [Problem Details, RFC 9457](https://www.rfc-editor.org/rfc/rfc9457). Fuera de Development desaparece `exceptionType` y `detail` pasa a ser un mensaje genérico, porque los textos de las excepciones pueden revelar nombres de servidores, SQL y rutas de archivos.

### ¿Propio o integrado?

**En proyectos reales, prefiere el gestor integrado.** Está mantenido, probado y se puede ampliar:

```csharp
builder.Services.AddProblemDetails();
// ...
app.UseExceptionHandler();
```

Para dar respuestas distintas según el tipo de excepción, implementa `IExceptionHandler` en vez de otro middleware. El middleware propio está aquí para enseñar cómo funciona por dentro la gestión de excepciones, y sirve cuando necesitas control total. Compara ambos:

```powershell
$env:ExceptionHandling__UseBuiltIn = "true"
```

La [guía de middleware propio](docs/es/04-custom-middleware.md#gestión-global-de-excepciones) los compara en detalle.

## Registro y métodos de extensión

Sigue la convención del framework: un método de extensión `Use...` por middleware.

```csharp
public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
    app.UseMiddleware<CorrelationIdMiddleware>();
```

Así `Program.cs` se lee como una lista de pasos. Deja las llamadas a la vista en ese archivo. Esconder todo el pipeline en un único `UseEverything()` oculta el orden, que es justo lo que necesita ver quien lo lee.

## Casos de uso reales

| Escenario | Mejor solución |
|---|---|
| Gestión centralizada de excepciones | Middleware: el **integrado** |
| Log de peticiones | Middleware |
| Ids de correlación | Middleware, más un `DelegatingHandler` para las llamadas salientes |
| Autenticación y autorización | Middleware integrado, un handler de autenticación y políticas |
| Limitación de peticiones | Middleware integrado, y también el gateway |
| CORS | Middleware integrado |
| Modo de mantenimiento | El balanceador si es posible; si no, middleware |
| Cabeceras de seguridad | Middleware o proxy inverso |
| Monitorización del rendimiento | Métricas integradas; middleware en casos sencillos |
| Filtrado por IP | Primero el firewall; el middleware como capa adicional |
| Validación de peticiones | **No es middleware**: validación del modelo y código de dominio |
| Versionado de la API | **No es middleware**: enrutamiento y metadatos del endpoint |

[07 - Casos de uso reales](docs/es/07-real-world-use-cases.md) explica cada uno con código.

## Errores comunes y buenas prácticas

| Error | Qué ocurre | Qué hacer |
|---|---|---|
| Registrar tarde la gestión de excepciones | No se gestionan los fallos anteriores | Regístrala cerca del principio |
| `UseAuthorization()` antes de `UseRouting()` | Los endpoints con `[Authorize]` lanzan una excepción | Enrutamiento, autenticación, autorización |
| `[EnableRateLimiting]` sin `UseRateLimiter()` | **Nada, y sin avisar: no hay límite** | Comprueba con un test que el límite funciona |
| `app.Run(handler)` junto a `MapControllers()` | Responde a todo; los controladores no se ejecutan | Reserva `Run` para las ramas |
| Cambiar cabeceras después de `next` | Excepción: la respuesta ya ha empezado | `Response.OnStarting` |
| Servicio scoped en un constructor convencional | En Production se comparte entre peticiones | Parámetro de `InvokeAsync` |
| Olvidar el `await` de `next(context)` | Se pierden excepciones; el código se ejecuta antes de tiempo | Usa siempre `await` o devuelve la tarea |
| Registrar cabeceras o cuerpos en los logs | Tokens y contraseñas en tus logs | Registra solo una lista de campos seguros |
| Reglas de negocio en el middleware | Difíciles de probar y de encontrar | Servicios, filtros o validación |

[08 - Buenas prácticas](docs/es/08-best-practices.md) explica los motivos e incluye una lista de comprobación.

## Tests

Desde la carpeta `src`:

```powershell
dotnet test
```

Los tests arrancan el `Program.cs` real en memoria con `WebApplicationFactory`. Comprueban el orden de ejecución, el cortocircuito, cada middleware propio y la mayoría de los integrados. También son un buen ejemplo de cómo probar un pipeline.

El [workflow de CI](.github/workflows/ci.yml) compila la solución y ejecuta los tests en GitHub Actions con cada push a `main` y cada pull request hacia esa rama.

## Referencias

**Documentación oficial** (en inglés)

- [ASP.NET Core Middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/)
- [Write custom ASP.NET Core middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/write)
- [Factory-based middleware activation](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/extensibility)
- [Handle errors in ASP.NET Core](https://learn.microsoft.com/aspnet/core/fundamentals/error-handling)
- [Routing](https://learn.microsoft.com/aspnet/core/fundamentals/routing)
- [Dependency injection](https://learn.microsoft.com/aspnet/core/fundamentals/dependency-injection)
- [Filters](https://learn.microsoft.com/aspnet/core/mvc/controllers/filters)
- [Integration tests](https://learn.microsoft.com/aspnet/core/test/integration-tests)

**Estándares y seguridad** (en inglés)

- [RFC 9457: Problem Details for HTTP APIs](https://www.rfc-editor.org/rfc/rfc9457)
- [RFC 9110: HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110)
- [W3C Trace Context](https://www.w3.org/TR/trace-context/)
- [OWASP HTTP Headers Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html)
- [MDN: Content Security Policy](https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/CSP)
