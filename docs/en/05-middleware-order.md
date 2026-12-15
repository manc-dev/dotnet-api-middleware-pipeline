# 05 - Middleware order

**English** | [Español](../es/05-middleware-order.md)

Previous: [04 - Custom middleware](04-custom-middleware.md) | [README](../../README.md) | Next: [06 - Branching](06-branching-and-short-circuiting.md)

## See it happen

From the `src` folder, start the API with log scopes hidden, which makes the output easier to follow:

```powershell
$env:Logging__Console__FormatterOptions__IncludeScopes = "false"
```

```powershell
dotnet run --project MiddlewarePipeline.Api
```

From another terminal:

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

The last two entries are the real timing and logging middleware. They are registered before A, so they finish after it.

The registration is an ordinary one:

```csharp
branch
    .UsePipelineStep("A")
    .UsePipelineStep("B")
    .UsePipelineStep("C")
```

Swap two of the lines and run it again. Nothing changes except the order.

## Two questions decide the order

For each component, ask:

1. **What does it need?** It must come *after* whatever provides that.
2. **What does it protect or observe?** It must come *before* that.

```mermaid
flowchart TD
    EH[Exception handling] -->|must wrap| ALL[Everything that can fail]
    R[Routing] -->|provides the endpoint| CORS[CORS]
    R -->|provides the endpoint| RL[Rate limiting]
    R -->|provides the endpoint| AZ[Authorization]
    AN[Authentication] -->|provides the user| AZ
    AN -->|provides the user, if you limit per user| RL
    CORS -->|errors must be readable by browsers| RL
    CORS --> AZ
    AZ -->|must approve before| OC[Output caching]
    AZ -->|must approve before| C[Controller]
```

The arrows are real constraints. Components without an arrow between them can go in either order.

## The reasoning, step by step

The code is in [`Program.cs`](../../src/MiddlewarePipeline.Api/Program.cs).

**Custom observability: correlation id, logging, timing.** They are outermost because they must cover all requests, including those that fail or are answered by a static file. The id goes first because the other two write log entries.

**Exception handling.** As early as possible. Logging goes *outside* so that it sees a normal response with status 500. If you swapped them, logging would see an exception pass through, with no status code yet. Both options are valid as long as you know which one you have.

**Security headers.** Before the first component that can answer, which is HTTPS redirection.

**HTTPS redirection.** Before doing any work for an insecure request.

**Static files.** Before routing and authentication: a stylesheet needs neither an endpoint nor a user. If your files are private, they should not be handled by this middleware at all.

**Routing.** Everything from here on can use `context.GetEndpoint()`.

**CORS.** Before all components that reject requests. Suppose authorization came first and answered 401 without CORS headers. The browser would hide the response and report a CORS error, and you would spend the afternoon debugging the wrong thing.

**Maintenance mode.** After CORS for the same reason. Before authentication, which may depend on what is being maintained.

**Health checks.** Before authentication and rate limiting, because a throttled probe looks like a dead instance.

**Authentication, rate limiting, authorization.** Authentication provides the user to the other two. See below for rate limiting.

**Request decompression.** After authorization: do not decompress a body that you are going to refuse.

**Output caching.** After authorization. Placed before it, a hit would be returned without checking who is asking.

**Controller endpoints.** They always execute last, wherever you write `MapControllers()`. That method *registers* endpoints; it does not place a component at that line.

## Where it depends on you

There is no universal sequence. These are the usual decisions:

| Decision | Option A | Option B |
|---|---|---|
| Rate limiting and authentication | **After:** limit per user or plan | **Before:** limit by IP, to protect an expensive login or token validation |
| Logging and exception handling | **Logging outside:** logs the final status | **Logging inside:** logs the raw exception, but not the response the client gets |
| Logging and static files | **Before:** logs all requests | **After:** less noise, and no record of static files |
| Compression and static files | **Before:** compresses them on the fly | **After:** when files are precompressed or a CDN handles it |
| Maintenance mode and static files | **After:** the frontend still loads and can show a message | **Before:** everything is blocked |
| Output caching and compression | **Cache inside (here):** stores one uncompressed copy, compresses on each hit | **Cache outside:** stores a copy per encoding. Must vary by `Accept-Encoding` |

You may even use two rate limiters: a generous one per IP before authentication at the gateway, and a precise one per user after it.

## What goes wrong, and how it looks

All of these were reproduced with .NET 10.

| Mistake | Symptom |
|---|---|
| Exception handling registered late | Exceptions from components before it become empty 500 responses in Production |
| `UseAuthorization()` before `UseRouting()` | `InvalidOperationException: Endpoint ... contains authorization metadata, but a middleware was not found that supports authorization` |
| `UseRateLimiter()` missing | No error. The limit does not exist |
| `app.Run(handler)` in the main pipeline | All requests get the handler's response, including those for controllers |
| `GetEndpoint()` before an explicit `UseRouting()` | `null` |

The `app.Run(handler)` case surprises people, because it happens even if the line comes *after* `MapControllers()`:

```csharp
app.MapControllers();                                     // Registers endpoints, executed at the end.
app.Run(context => context.Response.WriteAsync("Hello")); // Answers before that end is reached.
app.Run();                                                // Unrelated: this overload starts the server.
```

If you want a response for unmatched URLs, use `UseStatusCodePages()`, as this project does, or `MapFallbackToController()`.

## Exercise

You add a middleware that rejects requests without an `X-Tenant-Id` header and stores the tenant for later use. The controllers need the tenant, and so does the rate limiter, which counts per tenant. Browser clients must be able to read the rejection. Health checks have no tenant. Where does it go?

<details>
<summary>Answer</summary>

After CORS (browsers can read the rejection) and after health checks (they are not affected), but before the rate limiter (which needs the tenant). If the tenant must match the authenticated user, it also goes after authentication. So: between steps 15 and 16 of `Program.cs`.

</details>

## References

- [Middleware order](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/#middleware-order)
- [Routing concepts](https://learn.microsoft.com/aspnet/core/fundamentals/routing)
