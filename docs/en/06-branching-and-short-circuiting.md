# 06 - Branching and short-circuiting

**English** | [Español](../es/06-branching-and-short-circuiting.md)

Previous: [05 - Middleware order](05-middleware-order.md) | [README](../../README.md) | Next: [07 - Use cases](07-real-world-use-cases.md)

All demos are in [`PipelineDemoExtensions.cs`](../../src/MiddlewarePipeline.Api/Presentation/Extensions/PipelineDemoExtensions.cs). They show how the pipeline works; they are not a way to define an API. Endpoints in this project are controllers.

```mermaid
flowchart TD
    Q1{Must the request continue<br/>to the controllers afterwards?}
    Q1 -->|Yes| Q2{For all requests?}
    Q2 -->|Yes| Use
    Q2 -->|Only some| UseWhen
    Q1 -->|No| Q3{How do you select<br/>the requests?}
    Q3 -->|By path prefix| Map
    Q3 -->|By another condition| MapWhen
    Q3 -->|All that get here| Run
```

## `Use`: chaining

Adds a component that receives `next`.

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

In inline middleware, call `next(context)` and pass the context. An older overload, with `next()`, allocates more objects per request.

> The demo writes to the body after `next`, only to make the order visible. Do not do that in real middleware: it corrupts JSON and breaks responses with a `Content-Length`.

## `Run`: terminal

Adds a component without `next`. Whatever is registered after it in the same pipeline can never run.

```powershell
curl.exe http://localhost:5080/demos/run
```

```text
Handled by Run. The pipeline ends here.
```

Use it at the end of a branch. In the main pipeline it would answer for all your controllers; see [05](05-middleware-order.md#what-goes-wrong-and-how-it-looks).

`app.Run(handler)` and `app.Run()` are different methods. The second starts the application.

## `Map`: branch by path

Requests whose path begins with the prefix go into a separate pipeline and do not come back.

```powershell
curl.exe http://localhost:5080/demos/map/nested/x
```

```text
PathBase: /demos/map/nested
Path: /x
```

The prefix moves from `Path` to `PathBase`, and the rest stays in `Path`. Matching is by whole segments: `/demos/mapping` does not match `/demos/map`. If the branch does not answer, the result is a 404, even if a controller exists for that URL.

**Real use.** Mounting a separate component, such as a metrics exporter or a webhook receiver, with its own middleware.

### `Map` vs `MapControllers`

| | `app.Map("/path", branch => ...)` | `app.MapControllers()` |
|---|---|---|
| Works with | The middleware pipeline | Endpoint routing |
| Creates | A branch | One endpoint per controller action |
| Matches | Path prefixes, in registration order | Full route templates, best match first |
| Understands HTTP methods, `[Authorize]`, model binding | No | Yes |

There is a third one: `app.Map("/path", handler)` with a *request handler* instead of a branch creates a Minimal API endpoint. The compiler chooses the overload from the lambda. This project does not use it.

## `MapWhen`: branch by condition

Like `Map`, but with any condition on the `HttpContext`. It does not come back either.

```powershell
curl.exe http://localhost:5080/api/branching -H "X-Demo-Branch: mapwhen"
```

```json
{"message":"Answered by the MapWhen branch. The controller did not run."}
```

Without the header, the controller answers the same URL.

**Real use.** Treating requests for a specific host or port differently, such as an internal administration port.

## `UseWhen`: conditional middleware

Adds middleware only if the condition is met, and then continues with the main pipeline.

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
    A[Main pipeline] --> Q{Condition}
    Q -->|UseWhen: yes| B[Branch] --> C[Rest of the main pipeline]
    Q -->|no| C
    Q -.->|MapWhen: yes| D[Branch] -.-> E([End])
```

**Real use.** Applying something to `/api` only. [`Program.cs`](../../src/MiddlewarePipeline.Api/Program.cs) uses it for response caching on one path, and for the A, B, C demo.

A `UseWhen` branch can still short-circuit, by not calling `next`.

### Before you add a condition

If the condition is "for these endpoints", metadata is usually better than comparing paths, which breaks silently when somebody renames a route:

```csharp
// Fragile
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/reports"), branch => /* ... */);

// Robust: after UseRouting(), ask the endpoint itself.
var isReport = context.GetEndpoint()?.Metadata.GetMetadata<ReportAttribute>() is not null;
```

This is how `[Authorize]` and `[EnableRateLimiting]` work.

## Short-circuiting

Any component can end the request by not calling `next`.

```powershell
curl.exe "http://localhost:5080/api/diagnostics/pipeline-order?stopAt=B"
```

```text
[A] request in
[B] request in
[B] SHORT-CIRCUIT, next() is not called
[A] response out
```

| Component | Short-circuits when |
|---|---|
| HTTPS redirection | The request uses HTTP |
| Static files | The file exists |
| CORS | It is a preflight request |
| Maintenance mode | It is active, and the path is not exempt |
| Health checks | The path matches |
| Rate limiting | The limit is exceeded |
| Authorization | Access is denied |
| Output caching | There is a valid entry |

**When you do it yourself:**

- Set a status code. Otherwise the client gets an empty 200.
- Do not write to the response *and* call `next`. Either answer or pass the request on.
- Remember that components before yours still run their "after" part, whereas those after yours do not run at all. They cannot log or add headers.

## References

- [Branch the middleware pipeline](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/#branch-the-middleware-pipeline)
