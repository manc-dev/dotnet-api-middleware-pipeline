# 08 - Buenas prácticas

[English](../en/08-best-practices.md) | **Español**

Anterior: [07 - Casos de uso](07-real-world-use-cases.md) | [README](../../README.es.md)

## Diseño

**Mira primero las opciones integradas.** El framework tiene middleware para excepciones, logs, limitación de peticiones, caché, compresión, tiempos de espera y más. Está probado con mucho más tráfico del que tendrá el tuyo.

**Una responsabilidad por componente.** «Logs y autenticación» no se puede reordenar ni probar por separado.

**Cíñete a las preocupaciones transversales.** Si un componente necesita saber de productos o pedidos, su sitio es un filtro o un servicio.

**Ofrece un método de extensión y deja el orden a la vista.** `app.UseCorrelationId()` es claro. `app.UseCompanyDefaults()` esconde lo más importante.

## Ciclo de vida e inyección de dependencias

En la práctica, un middleware convencional es un singleton.

```csharp
// MAL: las peticiones simultáneas sobrescriben este campo.
public sealed class TimingMiddleware(RequestDelegate next)
{
    private long _start;
}
```

| Ciclo de vida del servicio | Constructor convencional | Parámetro de `InvokeAsync` | Constructor de `IMiddleware` |
|---|---|---|---|
| Singleton | Sí | Sí | Sí |
| Scoped | **No** | Sí | Sí |
| Transient | Funciona, pero la instancia vive tanto como la aplicación | Sí | Sí |

Para las opciones: `IOptions<T>` (se lee una vez), `IOptionsMonitor<T>` (singleton, ve los cambios) e `IOptionsSnapshot<T>` (**scoped**, ve los cambios).

**No resuelvas servicios scoped desde `app.Services`.** Es el proveedor *raíz*. En Development obtienes una excepción. En Production, una instancia que no se libera hasta el cierre. Durante una petición, usa parámetros de `InvokeAsync`. Al arrancar o en trabajos en segundo plano, crea un scope:

```csharp
await using var scope = app.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
```

**Activa la validación de scopes en todas partes** si el pequeño coste es aceptable, para que Production falle con la misma claridad que Development:

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});
```

## Asincronía y cancelación

- Usa siempre `await next(context)` o devuelve su tarea. Si no, se pierden excepciones y la respuesta puede terminar con trabajo todavía en curso.
- Si no hay nada que hacer después, devuelve la tarea directamente. Lo hace [`RequestResponseHeaderMiddleware`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs), y así evita una máquina de estados asíncrona.
- Nunca uses `.Result` ni `.Wait()`. Bloquean hilos y, con carga, el servidor deja de responder.
- Pasa `context.RequestAborted` a las operaciones de entrada y salida, salvo en trabajo que deba completarse en cualquier caso.
- No uses `HttpContext` cuando la petición ha terminado, por ejemplo en un `Task.Run`. Se reutiliza para otra petición. Copia los valores que necesites y entrega el trabajo a una cola procesada por un `BackgroundService`.

## Respuesta

- Cambia las cabeceras antes de que empiece la respuesta, o en `OnStarting`.
- Comprueba `Response.HasStarted` antes de escribir un error.
- O respondes o llamas a `next`. Nunca las dos cosas.

## Rendimiento

El middleware se ejecuta en **cada** petición, así que los costes pequeños se acumulan.

- Evita leer el cuerpo. Si tienes que hacerlo, limítalo a rutas concretas y restringe su tamaño.
- Usa `[LoggerMessage]` para las entradas de log que se escriben en cada petición.
- No hagas llamadas a bases de datos ni HTTP por petición sin una caché.
- Pon los componentes que rechazan peticiones con poco coste antes que los costosos.
- Mide antes de optimizar. Un middleware claro que tarda un microsegundo más suele ser el mejor.

## Seguridad

- **Registra una lista de lo permitido, no de lo prohibido.** Nunca registres `Authorization`, `Cookie`, API keys ni cuerpos. Piensa también en las query strings y las rutas.
- **Trata las cabeceras como datos no fiables.** Valida los valores que acaban en logs o respuestas.
- **No muestres excepciones** fuera de Development.
- **Ante un fallo, deniega.** Si una comprobación de seguridad lanza una excepción, la petición no debe continuar.
- **No escribas tu propia autenticación ni criptografía.** Como mucho, implementa un handler de autenticación.

## Tests

El orden es comportamiento, así que prueba el pipeline *real*. `WebApplicationFactory` lo arranca en memoria:

```csharp
await using var factory = new ApiFactory(settings: ("Maintenance:Enabled", "true"));

var response = await factory.CreateClient().GetAsync("/api/products");

Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
```

Estos tests detectan errores que compilan y fallan sin avisar, como olvidar `UseRateLimiter()`. Consulta [el proyecto de tests](../../src/MiddlewarePipeline.Api.Tests).

Para probar un middleware aislado, llámalo con un `DefaultHttpContext`. En ese caso no se ejecutan los callbacks de `OnStarting`, porque ningún servidor envía la respuesta.

## Lista de comprobación

- [ ] Ningún middleware integrado hace ya esto
- [ ] Es una preocupación transversal, no una regla de negocio
- [ ] Tiene una sola responsabilidad
- [ ] Se espera o se devuelve `next`, o no se llama a propósito
- [ ] No hay datos de la petición en campos
- [ ] No hay servicios scoped en un constructor convencional
- [ ] Las cabeceras se asignan antes de que empiece la respuesta
- [ ] No hay datos sensibles en los logs
- [ ] La posición en `Program.cs` tiene un motivo, escrito al lado
- [ ] Un test de integración cubre el comportamiento en el pipeline completo

## Referencias

- [ASP.NET Core best practices](https://learn.microsoft.com/aspnet/core/fundamentals/best-practices)
- [Dependency injection guidelines](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection/guidelines)
- [Test middleware](https://learn.microsoft.com/aspnet/core/test/middleware)
- [Integration tests](https://learn.microsoft.com/aspnet/core/test/integration-tests)
