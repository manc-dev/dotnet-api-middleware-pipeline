# 02 - Request and response lifecycle

**English** | [Español](../es/02-request-response-lifecycle.md)

Previous: [01 - Fundamentals](01-middleware-fundamentals.md) | [README](../../README.md) | Next: [03 - Built-in middleware](03-built-in-middleware.md)

## One request, step by step

`GET /api/products/1` in this project:

```mermaid
sequenceDiagram
    participant K as Kestrel
    participant M as Outer middleware (1-10)
    participant R as Routing (11)
    participant P as Policies: CORS, auth... (12-20)
    participant MVC as MVC (filters, binding)
    participant A as ProductsController

    K->>M: HttpContext created, DI scope available
    M->>R: next(context)
    Note over R: SetEndpoint(GetById)
    R->>P: next(context)
    Note over P: Read metadata from GetEndpoint()
    P->>MVC: Endpoint execution
    Note over MVC: Bind id = 1, run filters
    MVC->>A: GetById(1)
    A-->>MVC: ProductResponse
    Note over MVC: Serialize to JSON
    MVC-->>K: First byte written: OnStarting callbacks run, headers are sent
    MVC-->>P: returns
    P-->>R: returns
    R-->>M: returns
    Note over M: Log status and duration
    M-->>K: Request finished, scoped services disposed
```

1. **Kestrel** parses the HTTP request and creates the `HttpContext`.
2. **Outer middleware** runs. None of it knows which controller will handle the request.
3. **Routing** matches the URL and stores the endpoint in the context. Nothing executes yet.
4. **Policy middleware** reads the endpoint's metadata and may reject the request.
5. **MVC** binds parameters, validates the model, runs filters and calls the action.
6. **The result is serialized** into the response body.
7. **Control returns** through the middleware in reverse order.
8. **Scoped services are disposed.**

## Filters run inside the endpoint

MVC has its own, smaller pipeline of filters. It is nested within the last step of the middleware pipeline:

```mermaid
flowchart LR
    MW[Middleware] --> EP
    subgraph EP[Controller endpoint]
        direction LR
        AF[Authorization filters] --> RF[Resource filters] --> MB[Model binding] --> ACF[Action filters] --> ACT[Action] --> RES[Result filters]
    end
```

An exception filter therefore never sees an exception thrown by middleware. The exception middleware sees both kinds.

## The point of no return: `HasStarted`

Status code and headers are sent together with the first byte of the body. From then on `Response.HasStarted` is `true`, and changing them throws an `InvalidOperationException`.

```mermaid
stateDiagram-v2
    [*] --> Open: Request arrives
    Open --> Open: Set status and headers
    Open --> Started: First body byte
    note left of Started
        OnStarting callbacks run
        right before this
    end note
    Started --> Started: Write more body
    Started --> Completed: Pipeline returns
    Completed --> [*]: OnCompleted callbacks
```

| You want to | Do it |
|---|---|
| Set a header that does not depend on the result | Before `next`, or in `OnStarting` |
| Set a header that depends on the result (duration, status) | In `Response.OnStarting` |
| Make a header survive error handling, which clears the response | In `Response.OnStarting` |
| Read the final status code | After `await next(context)` |
| Do something once the response has been sent | In `Response.OnCompleted` |

`OnStarting` callbacks run in reverse order of registration. You can see it in this project's responses: `X-Correlation-ID`, registered first, is the last header.

### Why the correlation id uses `OnStarting`

Two situations break the simpler approach of setting the header before calling `next`:

- **Errors.** Exception handlers call `Response.Clear()`, which also removes the headers. Error responses, precisely those where the id matters, would lose it.
- **Cached responses.** A cache stores the headers together with the body. Replaying them would return the id of the *original* request. `OnStarting` runs afterwards and overwrites it.

The test `Caching_ReplaysTheBody_ButNotTheCorrelationId` checks the second case.

### Exceptions after the response has started

If an exception occurs when half of the body has been sent, the client already received `200 OK`. No handler can turn that into a 500. Both the built-in handler and [`GlobalExceptionHandlingMiddleware`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/GlobalExceptionHandlingMiddleware.cs) let the exception continue. Kestrel then aborts the connection, so that the client at least knows the response is incomplete.

## When the client disconnects

`HttpContext.RequestAborted` is cancelled if the client goes away. MVC passes that token to any `CancellationToken` parameter:

```csharp
[HttpGet("slow")]
public async Task<ActionResult<SlowResponse>> Slow(int delayMs = 800, CancellationToken cancellationToken = default)
{
    await Task.Delay(delayMs, cancellationToken);
    // ...
}
```

Try it. `--max-time` makes curl give up after half a second:

```powershell
curl.exe --max-time 0.5 "http://localhost:5080/api/diagnostics/slow?delayMs=5000"
```

```text
The client disconnected before the response was ready
HTTP GET /api/diagnostics/slow responded 499 in 502.3 ms (...)
```

The work stops after half a second rather than five. Without the token, the server would finish a response that nobody receives.

Only pass the token to work that is useless without the response. Once you have charged a credit card, saving the order must not be cancelled.

## Reading the request body

The body is a stream that can be read **once**. A middleware that reads it leaves nothing for model binding. If you cannot avoid it:

```csharp
context.Request.EnableBuffering();           // Keeps a copy, on disk if it is large.

using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
var body = await reader.ReadToEndAsync(context.RequestAborted);

context.Request.Body.Position = 0;           // Rewind for whoever comes next.
```

This costs memory and time on each request, and the content is often sensitive. A legitimate case is verifying a webhook signature, which is computed over the raw bytes. Limit it to that path.

## References

- [Request and response operations](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/request-response)
- [Filters in ASP.NET Core](https://learn.microsoft.com/aspnet/core/mvc/controllers/filters)
- [ASP.NET Core best practices](https://learn.microsoft.com/aspnet/core/fundamentals/best-practices)
