# 08 - Best practices

**English** | [Español](../es/08-best-practices.md)

Previous: [07 - Use cases](07-real-world-use-cases.md) | [README](../../README.md)

## Design

**Check the built-in options first.** There is framework middleware for exceptions, logging, rate limiting, caching, compression, timeouts and more. It is tested with far more traffic than yours will be.

**One responsibility per component.** "Logging and authentication" cannot be reordered or tested separately.

**Keep to cross-cutting concerns.** If a component needs to know about products or orders, it belongs in a filter or a service.

**Provide an extension method, and leave the order visible.** `app.UseCorrelationId()` is clear. `app.UseCompanyDefaults()` hides what matters most.

## Lifetime and dependency injection

A conventional middleware is a singleton in practice.

```csharp
// WRONG: concurrent requests overwrite this field.
public sealed class TimingMiddleware(RequestDelegate next)
{
    private long _start;
}
```

| Service lifetime | Conventional constructor | `InvokeAsync` parameter | `IMiddleware` constructor |
|---|---|---|---|
| Singleton | Yes | Yes | Yes |
| Scoped | **No** | Yes | Yes |
| Transient | Works, but the instance lives as long as the application | Yes | Yes |

For options: `IOptions<T>` (read once), `IOptionsMonitor<T>` (singleton, sees changes) and `IOptionsSnapshot<T>` (**scoped**, sees changes).

**Do not resolve scoped services from `app.Services`.** That is the *root* provider. In Development you get an exception. In Production you get an instance that is never released until shutdown. During a request, use `InvokeAsync` parameters. At startup or in background work, create a scope:

```csharp
await using var scope = app.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
```

**Turn scope validation on everywhere** if the small cost is acceptable, so that Production fails just as clearly as Development:

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});
```

## Async and cancellation

- Always `await next(context)`, or return its task. Without it, exceptions are lost and the response may end while work is still in progress.
- If there is nothing to do afterwards, return the task directly. [`RequestResponseHeaderMiddleware`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs) does that, which avoids an async state machine.
- Never use `.Result` or `.Wait()`. They block threads, and under load the server stops responding.
- Pass `context.RequestAborted` to I/O operations, except for work that must be completed regardless.
- Do not use `HttpContext` after the request has finished, in a `Task.Run` for example. It is reused for another request. Copy the values you need and hand the work to a queue processed by a `BackgroundService`.

## Response

- Change headers before the response starts, or in `OnStarting`.
- Check `Response.HasStarted` before writing an error.
- Either answer or call `next`. Never both.

## Performance

Middleware runs for **every** request, so small costs add up.

- Avoid reading the body. If you must, restrict it to specific paths and limit its size.
- Use `[LoggerMessage]` for log entries that are written on each request.
- Do not make database or HTTP calls per request without a cache.
- Put components that reject requests cheaply before expensive ones.
- Measure before optimizing. A clear middleware that takes one microsecond more is usually the better one.

## Security

- **Log an allow-list, not a block-list.** Never log `Authorization`, `Cookie`, API keys or bodies. Consider query strings and paths.
- **Treat headers as untrusted input.** Validate values that end up in logs or responses.
- **Do not reveal exceptions** outside Development.
- **Fail closed.** If a security check throws an exception, the request must not continue.
- **Do not write your own authentication or cryptography.** Implement an authentication handler at most.

## Testing

Order is behavior, so test the *real* pipeline. `WebApplicationFactory` starts it in memory:

```csharp
await using var factory = new ApiFactory(settings: ("Maintenance:Enabled", "true"));

var response = await factory.CreateClient().GetAsync("/api/products");

Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
```

Such tests catch mistakes that compile and fail silently, like a missing `UseRateLimiter()`. See [the test project](../../src/MiddlewarePipeline.Api.Tests).

To test one middleware alone, call it with a `DefaultHttpContext`. `OnStarting` callbacks do not run in that case, because no server sends the response.

## Review checklist

- [ ] No built-in middleware does this already
- [ ] It is a cross-cutting concern, not a business rule
- [ ] It has one responsibility
- [ ] `next` is awaited or returned, or deliberately not called
- [ ] No request data in fields
- [ ] No scoped services in a conventional constructor
- [ ] Headers are set before the response starts
- [ ] No sensitive data in logs
- [ ] The position in `Program.cs` has a reason, written next to it
- [ ] An integration test covers the behavior in the full pipeline

## References

- [ASP.NET Core best practices](https://learn.microsoft.com/aspnet/core/fundamentals/best-practices)
- [Dependency injection guidelines](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection/guidelines)
- [Test middleware](https://learn.microsoft.com/aspnet/core/test/middleware)
- [Integration tests](https://learn.microsoft.com/aspnet/core/test/integration-tests)
