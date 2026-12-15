# 01 - Fundamentos del middleware

[English](../en/01-middleware-fundamentals.md) | **Español**

[README](../../README.es.md) | Siguiente: [02 - Ciclo de vida de la petición](02-request-response-lifecycle.md)

## Las tres piezas básicas

**`HttpContext`** contiene todo lo relativo a una petición: `Request`, `Response`, `User`, `Items` (datos compartidos durante la petición), `RequestServices` (el scope de inyección de dependencias de la petición) y `RequestAborted` (un token que se cancela cuando el cliente se desconecta).

**`RequestDelegate`** es una función que procesa una petición:

```csharp
public delegate Task RequestDelegate(HttpContext context);
```

**Un middleware** recibe el siguiente `RequestDelegate` y produce otro que lo envuelve. Escrito sin ayuda del framework:

```csharp
app.Use(next =>                       // Se ejecuta UNA vez, al arrancar.
{
    return async context =>           // Se ejecuta en CADA petición.
    {
        Console.WriteLine("in");
        await next(context);
        Console.WriteLine("out");
    };
});
```

Todo lo demás (`app.Use(async (context, next) => ...)`, `UseMiddleware<T>()`) es una forma más cómoda de escribir esto.

## Cómo se construye la cadena

```csharp
app.UseA();
app.UseB();
app.MapControllers();
```

Cuando arranca la aplicación, ASP.NET Core compone los delegados del último al primero. Conceptualmente:

```csharp
RequestDelegate pipeline = A(B(Endpoint));
```

Si ningún componente responde, la petición llega a un delegado final que devuelve **404 Not Found**. Por eso una URL desconocida da un 404 aunque nadie haya escrito código para ella.

## Qué añade `WebApplication` por ti

`WebApplicationBuilder` añade cierto middleware si no lo haces tú:

| Se añade automáticamente | Cuándo |
|---|---|
| Página de excepciones para desarrolladores | En Development |
| `UseRouting()` | Si hay endpoints y no lo has llamado. Va al **principio** |
| `UseAuthentication()`, `UseAuthorization()` | Si sus servicios están registrados y no los has llamado |
| Ejecución del endpoint | Si hay endpoints. Va al **final** |

Así las aplicaciones pequeñas quedan cortas, pero se oculta el orden. Este proyecto llama explícitamente a `UseRouting()` y a los demás, porque su posición es justo lo que has venido a aprender.

El sitio donde llamas a `UseRouting()` tiene efectos visibles. Sin una llamada explícita, `context.GetEndpoint()` ya tiene valor en tu primer middleware. Con ella, es `null` en todo lo registrado antes.

## Tres formas de escribir middleware

**1. En línea**, para unas pocas líneas o un experimento:

```csharp
app.Use(async (context, next) =>
{
    await next(context);
});
```

**2. Clase convencional**, la opción habitual:

```csharp
public sealed class MyMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
    }
}
```

**3. Clase basada en factoría** (`IMiddleware`), creada en cada petición por el contenedor:

```csharp
public sealed class MyMiddleware : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        await next(context);
    }
}
```

[04 - Middleware propio](04-custom-middleware.md) compara las dos últimas.

## ¿Middleware, filtro u otra cosa?

| Usa | Cuando la lógica | Ejemplo |
|---|---|---|
| Middleware | Depende solo de HTTP y afecta a muchos endpoints, incluidas las peticiones que no llegan a ningún controlador | Id de correlación |
| Filtro de MVC | Necesita los argumentos de la acción, el estado del modelo o el resultado | Exigir una cabecera en algunas acciones |
| Metadatos del endpoint | Configura un middleware existente para un endpoint | `[Authorize]`, `[OutputCache]` |
| `DelegatingHandler` | Trata de llamadas HTTP **salientes** | Reenviar el id de correlación |
| Servicio o código de dominio | Es una regla de negocio | «Un pedido necesita al menos una línea» |

## Comprueba lo aprendido

1. `UseA()` se registra antes que `UseB()`. ¿Cuál ve primero la respuesta?
2. ¿Por qué una clase de middleware convencional no debe guardar datos de la petición en un campo?

<details>
<summary>Respuestas</summary>

1. B. Está más adentro, así que la respuesta pasa antes por él.
2. Hay una sola instancia para toda la aplicación. Las peticiones simultáneas sobrescribirían los datos de las demás. Usa variables locales, o `HttpContext.Items` para compartir datos con componentes posteriores.

</details>

## Referencias

- [ASP.NET Core Middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/)
- [WebApplication and WebApplicationBuilder](https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/webapplication) (el host es el mismo que usan los controladores)
- [HttpContext in ASP.NET Core](https://learn.microsoft.com/aspnet/core/fundamentals/use-http-context)
