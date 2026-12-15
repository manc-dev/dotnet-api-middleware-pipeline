# 03 - Middleware integrado

[English](../en/03-built-in-middleware.md) | **Español**

Anterior: [02 - Ciclo de vida](02-request-response-lifecycle.md) | [README](../../README.es.md) | Siguiente: [04 - Middleware propio](04-custom-middleware.md)

No lo actives todo. Cada middleware añade trabajo y configuración, y debe ganarse su sitio resolviendo un problema que tengas.

| Si tu API... | Valora |
|---|---|
| Existe | Gestor de excepciones, HTTPS, autenticación y autorización |
| La llama una aplicación de navegador desde otro origen | CORS |
| Es pública | Limitación de peticiones |
| Está detrás de un balanceador o en Kubernetes | Health checks, [cabeceras reenviadas](#cabeceras-reenviadas) |
| Sirve repetidamente los mismos datos costosos | Caché de salida |
| No tiene un proxy o CDN que comprima | Compresión de respuestas |
| Recibe cuerpos JSON grandes | Descompresión de peticiones |

**Contenido:** [Gestor de excepciones](#gestor-de-excepciones) · [Redirección a HTTPS](#redirección-a-https) · [HSTS](#hsts) · [Archivos estáticos](#archivos-estáticos) · [Enrutamiento](#enrutamiento) · [CORS](#cors) · [Autenticación](#autenticación) · [Autorización](#autorización) · [Limitación de peticiones](#limitación-de-peticiones) · [Caché de salida](#caché-de-salida) · [Caché de respuestas](#caché-de-respuestas) · [Compresión de respuestas](#compresión-de-respuestas) · [Descompresión de peticiones](#descompresión-de-peticiones) · [Health checks](#health-checks) · [Cabeceras reenviadas](#cabeceras-reenviadas)

## Gestor de excepciones

**Qué hace.** Captura las excepciones no controladas, las registra en el log, limpia la respuesta y escribe un error.

**Cuándo.** Siempre, salvo que tengas un equivalente propio.

```csharp
builder.Services.AddProblemDetails();
// ...
app.UseExceptionHandler();
```

**Opciones**

- `StatusCodeSelector` convierte excepciones en códigos de estado. Este proyecto lo usa.
- Las implementaciones de `IExceptionHandler`, añadidas con `AddExceptionHandler<T>()`, gestionan tipos concretos de excepción. Se ejecutan en orden de registro hasta que una devuelve `true`.

**Ubicación.** Al principio: solo protege lo que viene después.

**Errores comunes**

- Llamar a `UseExceptionHandler()` sin `AddProblemDetails()`, sin una ruta y sin un delegado que gestione el error. La aplicación falla al arrancar.
- Esperar que gestione un 404 o un 401. Son respuestas, no excepciones; `UseStatusCodePages()` les añade un cuerpo.
- Devolver `exception.Message` a los clientes en producción.

**Pruébalo:** pon `ExceptionHandling:UseBuiltIn` a `true` y llama a `GET /api/diagnostics/error`. [Documentación](https://learn.microsoft.com/aspnet/core/fundamentals/error-handling)

## Redirección a HTTPS

**Qué hace.** Responde a las peticiones HTTP con una redirección 307 a la dirección HTTPS.

**Cuándo.** Si la aplicación recibe tráfico HTTP directamente. En una API es más seguro no escuchar en HTTP: cuando la primera petición recibe la redirección, ya ha enviado su token sin cifrar.

```csharp
app.UseHttpsRedirection();
```

**Opciones.** `HttpsPort` y `RedirectStatusCode`, mediante `AddHttpsRedirection()`. El 307 por defecto es temporal. Usa 308 solo cuando lo tengas claro, porque los navegadores lo recuerdan.

**Ubicación.** Antes de los archivos estáticos y de cualquier cosa que devuelva contenido.

**Errores comunes**

- Un bucle de redirecciones detrás de un proxy que termina TLS: la aplicación siempre ve HTTP. Configura las [cabeceras reenviadas](#cabeceras-reenviadas).
- Ignorar en producción el aviso `Failed to determine the https port for redirect`. Significa que no se está redirigiendo nada.

**Pruébalo:** ejecuta el perfil `https` y llama a `http://localhost:5080/api/products`. [Documentación](https://learn.microsoft.com/aspnet/core/security/enforcing-ssl)

## HSTS

**Qué hace.** Envía `Strict-Transport-Security`. A partir de ahí, el navegador usa HTTPS en ese dominio sin probar antes HTTP.

**Cuándo.** Sitios en producción que se visitan con un navegador. Otros clientes HTTP ignoran la cabecera.

```csharp
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365)); // Por defecto son 30 días.
// ...
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
```

**Opciones.** `MaxAge`, `IncludeSubDomains`, `Preload` y `ExcludedHosts`, que contiene `localhost` por defecto.

**Ubicación.** Antes de la redirección a HTTPS. La cabecera solo se envía en respuestas HTTPS.

**Errores comunes**

- Empezar con un `MaxAge` largo. Los navegadores lo recuerdan, así que no puedes dar marcha atrás sin más. Empieza con un valor corto y auméntalo.
- Usar `IncludeSubDomains` cuando algún subdominio todavía necesita HTTP.

[Documentación](https://learn.microsoft.com/aspnet/core/security/enforcing-ssl)

## Archivos estáticos

**Qué hace.** Si la ruta coincide con un archivo de `wwwroot`, lo envía y hace cortocircuito.

**Cuándo.** Si la aplicación aloja un frontend, imágenes o documentación. Una API pura no lo necesita.

```csharp
app.UseStaticFiles();
```

**Opciones.** `RequestPath`, `FileProvider` para servir otra carpeta y `OnPrepareResponse` para añadir cabeceras de caché.

**Ubicación.** Antes del enrutamiento y la autenticación, para que los archivos públicos salgan baratos. Después de la compresión y de las cabeceras de seguridad, para que también se apliquen a los archivos.

**Errores comunes**

- Poner archivos privados en `wwwroot`. Son públicos. Sirve los archivos protegidos desde una acción con `[Authorize]`.
- Servir archivos subidos por usuarios desde el mismo origen que la aplicación, lo que facilita ataques XSS.

**Alternativa.** `app.MapStaticAssets()` (desde .NET 9) sirve como endpoints los archivos conocidos al compilar, precomprimidos y con una huella en el nombre. Prefiérelo para los recursos que se publican con la aplicación. `UseStaticFiles()` sigue siendo adecuado para archivos que aparecen en tiempo de ejecución.

**Pruébalo:** `GET /index.html`. [Documentación](https://learn.microsoft.com/aspnet/core/fundamentals/static-files)

## Enrutamiento

**Qué hace.** `UseRouting()` selecciona el endpoint que corresponde a la URL. El endpoint se ejecuta al final del pipeline.

**Cuándo.** Siempre que haya controladores. `WebApplication` lo añade al principio si no lo llamas. Llámalo tú para controlar su posición.

```csharp
app.UseRouting();
// Aquí van los componentes que dependen del endpoint.
app.MapControllers();
```

**Opciones.** `AddRouting(options => options.LowercaseUrls = true)`; restricciones de ruta como `{id:int}`.

**Ubicación.** Después de lo que no necesita el endpoint (archivos estáticos). Antes de lo que sí lo necesita (CORS, limitación de peticiones, autorización, caché de salida).

**Errores comunes**

- Reescribir la ruta (`UseRewriter`, `UsePathBase`) cuando el enrutamiento ya ha elegido.
- Leer `context.GetEndpoint()` antes de `UseRouting()`. Es `null`.

**Pruébalo:** `GET /api/diagnostics` muestra el endpoint seleccionado. [Documentación](https://learn.microsoft.com/aspnet/core/fundamentals/routing)

## CORS

**Qué hace.** Indica a los **navegadores** qué otros orígenes pueden leer las respuestas de esta API, y responde a sus peticiones preflight (`OPTIONS`).

**Cuándo.** Un frontend en un origen (`https://app.example.com`) llama a una API en otro (`https://api.example.com`). Cuentan el esquema, el host y el puerto.

```csharp
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins("https://app.example.com")
    .WithMethods("GET", "POST")
    .WithHeaders("Content-Type", "X-Api-Key")
    .WithExposedHeaders("X-Correlation-ID")));
// ...
app.UseCors();
```

**Opciones.** `WithExposedHeaders` se olvida con facilidad: sin él, JavaScript no puede leer tus cabeceras de respuesta propias. `SetPreflightMaxAge` reduce el número de peticiones preflight. Las políticas con nombre se aplican con `[EnableCors("name")]`.

**Ubicación.** Después del enrutamiento, para que funcione `[EnableCors]`. Antes de cualquier cosa que pueda rechazar una petición. Una petición preflight no lleva credenciales, así que la autorización la rechazaría; y el navegador muestra un 401 o un 503 sin cabeceras CORS como un confuso error de CORS.

**Errores comunes**

- Creer que CORS protege la API. No bloquea peticiones: `curl` lo ignora e, incluso con un origen no permitido, la acción se ejecuta y solo el *navegador* oculta el resultado. Lo que protege es la autenticación.
- Una barra final en el origen. `https://app.example.com/` nunca coincide.
- `AllowAnyOrigin()` con `AllowCredentials()`, que no es válido y lanza una excepción.

**Pruébalo:** envía `Origin: http://localhost:5173`, después otro origen, y compara las cabeceras. [Documentación](https://learn.microsoft.com/aspnet/core/security/cors)

## Autenticación

**Qué hace.** Ejecuta el handler del esquema por defecto y asigna `HttpContext.User`. **No rechaza a nadie**: una petición sin credenciales válidas continúa como anónima.

**Cuándo.** Siempre que algún endpoint necesite saber quién llama.

```csharp
builder.Services.AddAuthentication(DemoApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoApiKeyAuthenticationHandler>(
        DemoApiKeyAuthenticationHandler.SchemeName, configureOptions: null);
// ...
app.UseAuthentication();
```

Este proyecto usa un pequeño [handler de API key](../../src/MiddlewarePipeline.Api/Presentation/Authentication/DemoApiKeyAuthenticationHandler.cs) para funcionar sin servicios externos. Una API real usaría normalmente `AddJwtBearer()`, del paquete `Microsoft.AspNetCore.Authentication.JwtBearer`, con un proveedor de identidad. El pipeline no cambia.

**Opciones.** Pertenecen a cada esquema. En JWT: autoridad, audiencia y validación del token.

**Ubicación.** Antes de la autorización y de cualquier cosa que lea `HttpContext.User`.

**Errores comunes**

- Escribir un middleware que valida tokens. Usa o escribe un *handler* de autenticación, que se integra con `[Authorize]`, con varios esquemas y con las respuestas 401 y 403 correctas.
- Leer `HttpContext.User` en un componente situado antes de este.

**Pruébalo:** `GET /api/secure/profile` con y sin `X-Api-Key: demo-reader-key`. [Documentación](https://learn.microsoft.com/aspnet/core/security/authentication/)

## Autorización

**Qué hace.** Compara al usuario con los requisitos de `[Authorize]` del endpoint. El resultado es 401 si es anónimo y 403 si se le conoce pero no tiene permiso.

**Cuándo.** Junto con la autenticación.

```csharp
builder.Services.AddAuthorization();
// ...
app.UseAuthentication();
app.UseAuthorization();
```

**Opciones.** Políticas: `AddAuthorizationBuilder().AddPolicy("CanRefund", policy => policy.RequireClaim("permission", "refund"))`. Valora una `FallbackPolicy` que exija autenticación en todos los endpoints sin atributo. Así, olvidar un `[Authorize]` no tiene consecuencias.

**Ubicación.** Después del enrutamiento **y** de la autenticación.

**Errores comunes**

- Llamarla antes de `UseRouting()`. Los endpoints protegidos fallan con `Endpoint ... contains authorization metadata, but a middleware was not found that supports authorization`.
- Comprobar solo el rol y no los datos. «¿Puede el usuario 5 ver el pedido 12?» es una pregunta para la autorización basada en recursos, en tu código.

**Pruébalo:** `GET /api/secure/admin` con cada clave. [Documentación](https://learn.microsoft.com/aspnet/core/security/authorization/introduction)

## Limitación de peticiones

**Qué hace.** Limita cuántas peticiones puede hacer un cliente y rechaza el resto.

**Cuándo.** APIs públicas, endpoints de inicio de sesión y operaciones costosas.

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("per-client", context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromSeconds(10) }));
});
// ...
app.UseRateLimiter();
```

**Opciones**

| Algoritmo | Comportamiento | Adecuado para |
|---|---|---|
| Ventana fija | N por periodo. Permite una ráfaga en el límite entre dos periodos | Límites sencillos |
| Ventana deslizante | Suaviza esa ráfaga | APIs públicas |
| Token bucket | Permite ráfagas cortas y limita la media | Clientes interactivos |
| Concurrencia | N al mismo tiempo | Operaciones costosas |

`GlobalLimiter` se aplica a todos los endpoints. `OnRejected` personaliza la respuesta; aquí añade `Retry-After` y Problem Details.

**Ubicación.** Después del enrutamiento si usas `[EnableRateLimiting]`. Después de la autenticación para contar por usuario; antes, para proteger la propia autenticación.

**Errores comunes**

- Olvidar `UseRateLimiter()`. El atributo se ignora sin ningún error ni aviso.
- Mantener el código de rechazo por defecto, que es 503 en lugar de 429.
- Usar un único contador compartido (`AddFixedWindowLimiter("name", ...)`) esperando uno por cliente. Un solo cliente puede bloquear entonces a todos. Crea particiones como en el ejemplo.
- Crear particiones por IP detrás de un proxy sin cabeceras reenviadas: todos los clientes parecen uno.
- Olvidar que los contadores están en memoria. Con tres instancias, el límite real puede ser hasta tres veces mayor. Usa el gateway para límites globales exactos y para protegerte de ataques DDoS.

**Pruébalo:** llama a `GET /api/diagnostics/rate-limited` seis veces en diez segundos. [Documentación](https://learn.microsoft.com/aspnet/core/performance/rate-limit)

## Caché de salida

**Qué hace.** Guarda las respuestas en el servidor y las reproduce sin ejecutar la acción. Decide el **servidor**; los clientes no pueden saltársela.

**Cuándo.** Respuestas costosas, muy solicitadas e iguales para muchos clientes.

```csharp
builder.Services.AddOutputCache();
// ...
app.UseOutputCache();
```

```csharp
[HttpGet("output")]
[OutputCache(Duration = 10)]
public ActionResult<GeneratedAtResponse> CachedByServer() => /* ... */;
```

**Opciones.** `Duration`; `VaryByQueryKeys`, `VaryByHeaderNames` y `VaryByRouteValueNames`; `Tags`, para invalidar con `IOutputCacheStore.EvictByTagAsync`; almacenamiento en Redis, para compartir la caché entre instancias.

**Ubicación.** Después de CORS, y después de la autenticación y la autorización.

**Errores comunes**

- Esperar que se guarden respuestas autenticadas. Por defecto solo se guardan peticiones `GET` y `HEAD` con respuesta 200, sin cookies nuevas y sin autenticación. Ese comportamiento evita mostrar a un usuario los datos de otro; ten mucho cuidado al cambiarlo.
- Olvidar un `VaryBy` para algo que cambia la respuesta, como la cabecera de idioma.

**Pruébalo:** llama dos veces a `GET /api/caching/output`. `generatedAt` no cambia, y la segunda respuesta lleva la cabecera `Age`. [Documentación](https://learn.microsoft.com/aspnet/core/performance/caching/output)

## Caché de respuestas

**Qué hace.** Implementa la caché HTTP estándar. Solo guarda respuestas si su cabecera `Cache-Control` lo permite, y respeta lo que pide el cliente.

**Cuándo.** Menos a menudo de lo que parece. Lo valioso son las *cabeceras*, porque las usan navegadores y CDN, y `[ResponseCache]` las envía **sin** este middleware. Añádelo solo si además quieres una copia en la memoria del servidor según las reglas de HTTP.

```csharp
builder.Services.AddResponseCaching();
// ...
app.UseResponseCaching();
```

```csharp
[HttpGet("response")]
[ResponseCache(Duration = 10, Location = ResponseCacheLocation.Any)]
public ActionResult<GeneratedAtResponse> CachedByHeaders() => /* ... */;
```

| | Caché de salida | Caché de respuestas |
|---|---|---|
| Quién decide | El servidor | Las cabeceras HTTP |
| ¿Puede saltársela el cliente? | No | Sí, con `Cache-Control: no-cache` |
| ¿Puedes invalidarla? | Sí, por etiqueta | No |
| ¿Se guarda en navegadores y CDN? | No | Sí, gracias a las cabeceras |

**Opciones.** `MaximumBodySize`, `SizeLimit` y `UseCaseSensitivePaths`.

**Ubicación.** Después de CORS. Este proyecto la activa con `UseWhen` en una sola ruta, únicamente para poder comparar. En una aplicación real elige una de las dos.

**Errores comunes**

- `Location = Any` con datos personales, que permite guardarlos a proxies compartidos.
- Probar con el botón de recargar del navegador. Envía `Cache-Control: no-cache` o `max-age=0` y parece demostrar que la caché no funciona.

**Pruébalo:** llama dos veces a `GET /api/caching/response` y después con `Cache-Control: no-cache`. [Documentación](https://learn.microsoft.com/aspnet/core/performance/caching/middleware)

## Compresión de respuestas

**Qué hace.** Comprime el cuerpo con Brotli o gzip si el cliente envía `Accept-Encoding`.

**Cuándo.** Si la aplicación está expuesta directamente. Nginx, IIS y las CDN suelen hacerlo mejor.

```csharp
builder.Services.AddResponseCompression();
// ...
app.UseResponseCompression();
```

**Opciones.** `EnableForHttps`, `MimeTypes` y el nivel de compresión de cada proveedor.

**Ubicación.** Antes de cualquier cosa que escriba un cuerpo que quieras comprimir.

**Errores comunes**

- No entender por qué no se comprime nada en HTTPS. Está desactivado por defecto a causa de los [ataques CRIME y BREACH](https://en.wikipedia.org/wiki/BREACH), que deducen secretos a partir del tamaño de las respuestas comprimidas. Actívalo solo si tus respuestas nunca mezclan secretos con datos controlados por otros.
- Comprimir imágenes o archivos ZIP. Ya están comprimidos.

**Pruébalo** (en HTTP): `GET /api/products` con `Accept-Encoding: br`. [Documentación](https://learn.microsoft.com/aspnet/core/performance/response-compression)

## Descompresión de peticiones

**Qué hace.** Descomprime los cuerpos de petición que llevan la cabecera `Content-Encoding`, para que el model binding funcione con normalidad.

**Cuándo.** Los clientes envían cuerpos grandes: importaciones masivas, telemetría.

```csharp
builder.Services.AddRequestDecompression();
// ...
app.UseRequestDecompression();
```

**Opciones.** `DecompressionProviders`, para añadir formatos. Se incluyen Brotli, deflate y gzip.

**Ubicación.** Antes de que algo lea el cuerpo. Después del enrutamiento, para poder aplicar el `[RequestSizeLimit]` del endpoint a los datos descomprimidos. Aquí va también después de la autorización, para no gastar CPU con quien no tiene acceso.

**Errores comunes**

- Aumentar o desactivar los límites de tamaño. Un archivo comprimido pequeño puede ocupar gigabytes al expandirse (una «bomba zip»), y el límite sobre los datos descomprimidos es tu protección.

**Pruébalo** en Bash:

```bash
echo '{"name":"Desk lamp","price":12.5}' | gzip | curl -i http://localhost:5080/api/products \
  -H "Content-Type: application/json" -H "Content-Encoding: gzip" --data-binary @-
```

[Documentación](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/request-decompression)

## Health checks

**Qué hace.** Informa de si la aplicación puede trabajar, para balanceadores, Kubernetes y monitorización.

**Cuándo.** Cualquier servicio desplegado.

```csharp
builder.Services.AddHealthChecks()
    .AddCheck<ProductRepositoryHealthCheck>("product-repository", tags: ["ready"]);
// ...
app.UseHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.UseHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
```

| Sonda | Pregunta | Si falla |
|---|---|---|
| Liveness | ¿Responde el proceso? | Se reinicia |
| Readiness | ¿Puede atender peticiones ahora? | Deja de recibir tráfico por el momento |

**Opciones.** `Predicate` selecciona comprobaciones, `ResultStatusCodes` convierte resultados en códigos de estado (por defecto, `Unhealthy` es 503 y `Degraded` es 200) y `ResponseWriter` da formato a la salida.

**Ubicación.** Como middleware: antes de la autenticación y la limitación de peticiones. Como alternativa, `app.MapHealthChecks("/health")` registra un *endpoint*, y es lo que Microsoft recomienda si necesitas características por endpoint, como `.RequireAuthorization()` o `.RequireHost()`. Este proyecto usa la versión de middleware porque se ve mejor su posición en el pipeline.

**Errores comunes**

- Comprobar la base de datos en la sonda de *liveness*. Una caída breve de la base de datos reinicia entonces todas las instancias y empeora la situación.
- Publicar en internet detalles como errores de conexión o versiones.

**Pruébalo:** `GET /health/live` y `GET /health/ready`. [Documentación](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks)

## Cabeceras reenviadas

No está activado aquí, porque este proyecto se ejecuta sin proxy, pero lo necesitarás en la mayoría de los despliegues. Detrás de un proxy inverso, la conexión viene del *proxy*: `RemoteIpAddress` es la dirección del proxy y `Request.Scheme` suele ser `http`. Eso rompe la redirección a HTTPS, la limitación por IP y los enlaces generados.

```csharp
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Add(IPAddress.Parse("10.0.0.10")); // Tu proxy.
});
// ...
app.UseForwardedHeaders(); // Al principio del todo.
```

**Confía solo en proxies conocidos.** Cualquiera puede enviar `X-Forwarded-For`. Si la aceptas de cualquier origen, los clientes pueden elegir su propia dirección IP. [Documentación](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer)
