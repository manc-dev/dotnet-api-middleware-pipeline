# 01 - Middleware fundamentals

**English** | [Español](../es/01-middleware-fundamentals.md)

[README](../../README.md) | Next: [02 - Request/response lifecycle](02-request-response-lifecycle.md)

## The three building blocks

**`HttpContext`** holds everything about one request: `Request`, `Response`, `User`, `Items` (data shared during the request), `RequestServices` (the request's DI scope) and `RequestAborted` (a token cancelled when the client disconnects).

**`RequestDelegate`** is a function that processes a request:

```csharp
public delegate Task RequestDelegate(HttpContext context);
```

**A middleware** receives the next `RequestDelegate` and produces a new one that wraps it. Written without any framework help:

```csharp
app.Use(next =>                       // Runs ONCE, at startup.
{
    return async context =>           // Runs for EVERY request.
    {
        Console.WriteLine("in");
        await next(context);
        Console.WriteLine("out");
    };
});
```

Everything else (`app.Use(async (context, next) => ...)`, `UseMiddleware<T>()`) is a more convenient way to write this.

## How the chain is built

```csharp
app.UseA();
app.UseB();
app.MapControllers();
```

When the application starts, ASP.NET Core composes the delegates from last to first. Conceptually:

```csharp
RequestDelegate pipeline = A(B(Endpoint));
```

If no component answers, the request reaches a default delegate at the end that returns **404 Not Found**. That is why an unknown URL gives a 404 although nobody wrote code for it.

## What `WebApplication` adds for you

`WebApplicationBuilder` adds some middleware if you do not:

| Added automatically | When |
|---|---|
| Developer exception page | In Development |
| `UseRouting()` | If there are endpoints and you did not call it. It goes at the **start** |
| `UseAuthentication()`, `UseAuthorization()` | If their services are registered and you did not call them |
| Endpoint execution | If there are endpoints. It goes at the **end** |

This keeps small applications short, but hides the order. This project calls `UseRouting()` and the others explicitly, because their position is what you are here to learn.

Where you call `UseRouting()` has visible effects. Without an explicit call, `context.GetEndpoint()` already has a value in your first middleware. With one, it is `null` in everything registered before it.

## Three ways to write middleware

**1. Inline**, for a few lines or an experiment:

```csharp
app.Use(async (context, next) =>
{
    await next(context);
});
```

**2. Conventional class**, the usual choice:

```csharp
public sealed class MyMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
    }
}
```

**3. Factory-based class** (`IMiddleware`), created per request by the DI container:

```csharp
public sealed class MyMiddleware : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        await next(context);
    }
}
```

[04 - Custom middleware](04-custom-middleware.md) compares the last two.

## Middleware, filter, or something else?

| Use | When the logic | Example |
|---|---|---|
| Middleware | Depends only on HTTP and covers many endpoints, including requests that match no controller | Correlation id |
| MVC filter | Needs action arguments, model state or the action result | Requiring a header for some actions |
| Endpoint metadata | Configures existing middleware for one endpoint | `[Authorize]`, `[OutputCache]` |
| `DelegatingHandler` | Concerns **outgoing** HTTP calls | Forwarding the correlation id |
| Service or domain code | Is a business rule | "An order needs at least one line" |

## Check your understanding

1. `UseA()` is registered before `UseB()`. Which one sees the response first?
2. Why should a conventional middleware class not keep request data in a field?

<details>
<summary>Answers</summary>

1. B. It is further in, so the response passes through it first.
2. There is one instance for the whole application. Concurrent requests would overwrite each other's data. Use local variables, or `HttpContext.Items` to share data with later components.

</details>

## References

- [ASP.NET Core Middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/)
- [WebApplication and WebApplicationBuilder](https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/webapplication) (the host is the same one that controllers use)
- [HttpContext in ASP.NET Core](https://learn.microsoft.com/aspnet/core/fundamentals/use-http-context)
