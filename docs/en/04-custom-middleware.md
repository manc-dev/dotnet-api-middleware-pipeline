# 04 - Custom middleware

**English** | [Español](../es/04-custom-middleware.md)

Previous: [03 - Built-in middleware](03-built-in-middleware.md) | [README](../../README.md) | Next: [05 - Middleware order](05-middleware-order.md)

## Anatomy of a middleware class

```csharp
public sealed class ExampleMiddleware(
    RequestDelegate next,                        // Required: the rest of the pipeline.
    ILogger<ExampleMiddleware> logger)           // Singleton services only.
{
    public async Task InvokeAsync(
        HttpContext context,                     // Required, and always first.
        IMyScopedService service)                // Scoped services go here.
    {
        // Before
        await next(context);
        // After
    }
}
```

There is no interface. `UseMiddleware<T>()` looks for a public method named `InvokeAsync` (or `Invoke`) that returns a `Task` and takes an `HttpContext` first. A typo is therefore an error at startup, not at compile time.

### Conventional or `IMiddleware`?

| | Conventional | `IMiddleware` |
|---|---|---|
| Instances | One for the application | One per request (if registered as scoped or transient) |
| DI registration | Not needed | Required |
| Scoped services | `InvokeAsync` parameters | Constructor |
| Extra arguments | `UseMiddleware<T>("A")` | `NotSupportedException` |
| Can keep state in fields | Only immutable or thread-safe state | Yes, if not registered as a singleton |

Use the conventional form unless you have a reason not to. Forgetting to register an `IMiddleware` gives `No service for type '...' has been registered` on **each request**, rather than at startup.

If you register an `IMiddleware` as a *singleton*, you are back to the rules for conventional middleware: no scoped services in its constructor.

## Correlation id

[`CorrelationIdMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/CorrelationIdMiddleware.cs)

**Purpose.** A user's click may cross a gateway, three services and a queue. If they all log the same id, one search returns the whole story.

```mermaid
sequenceDiagram
    participant Client
    participant Orders
    participant Payments
    Client->>Orders: POST /orders
    Note over Orders: No id received: generate "7f1c..."
    Orders->>Payments: POST /payments, X-Correlation-ID: 7f1c...
    Note over Payments: Valid id received: use it
    Payments-->>Orders: 200, X-Correlation-ID: 7f1c...
    Orders-->>Client: 201, X-Correlation-ID: 7f1c...
```

**When to use.** Several services, or a support team that receives ids from customers.

**Where.** First, so that all log entries include the id.

**Request and response**

```powershell
curl.exe -i http://localhost:5080/api/diagnostics/correlation-id -H "X-Correlation-ID: 7f1c2c1e-6a0f-4c57-9a3e-2d9d4a3b8c11"
```

```http
HTTP/1.1 200 OK
X-Correlation-ID: 7f1c2c1e-6a0f-4c57-9a3e-2d9d4a3b8c11

{"correlationId":"7f1c2c1e-6a0f-4c57-9a3e-2d9d4a3b8c11","explanation":"..."}
```

Send `not-a-guid` instead, and you get a newly generated id.

**Details worth noticing**

- The value comes from outside and ends up in logs, so it is validated. If your clients use another format, accept a short list of characters with a maximum length.
- `BeginScope` adds the id to all entries written during the request, including those of the framework. The console shows it because `IncludeScopes` is enabled.
- The id is for *finding* things, never for security. Anybody can send any id.

**Built-in alternative.** ASP.NET Core already supports [W3C Trace Context](https://www.w3.org/TR/trace-context/): `HttpClient` sends a `traceparent` header and logs include a `TraceId`. With OpenTelemetry, prefer that for tracing between services. A correlation id remains useful as a simple value to show to users, or with systems that do not support the standard. [07](07-real-world-use-cases.md#3-correlation-ids-in-microservices) shows how to forward it.

## Request logging

[`RequestLoggingMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestLoggingMiddleware.cs)

**Purpose.** One entry per request with timestamp, method, path, status and duration. It answers the first questions of any investigation: did the request arrive, what did we answer, how long did it take, and since when does it fail?

**When to use.** Practically always, in this form or a built-in one.

**Where.** After the correlation id, so that entries include it. *Outside* exception handling, so that it sees the final status code.

**Request and behavior**

```powershell
curl.exe http://localhost:5080/api/products
```

```text
HTTP GET /api/products responded 200 in 12.3 ms (started 2026-01-01T10:00:00.0000000+00:00)
```

**Details worth noticing**

- The values are *structured*: `{StatusCode}` is a field you can query (`StatusCode >= 500`), not just text. Never build log messages with string interpolation (`$"..."`), which loses that.
- Headers, bodies and query strings are not logged. `Authorization` contains credentials, bodies contain passwords, and query strings such as `?token=...` may too. Paths can also contain personal data (`/users/jane@example.com`), so design your URLs accordingly.
- `[LoggerMessage]` generates efficient code for something that runs on every request.

**Built-in alternative.** `UseHttpLogging()` with `AddHttpLogging()` logs the fields that you select, and redacts headers not on its allow-list. Use it when you need headers or bodies, while diagnosing a problem for example. [Docs](https://learn.microsoft.com/aspnet/core/fundamentals/http-logging/)

## Global exception handling

[`GlobalExceptionHandlingMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/GlobalExceptionHandlingMiddleware.cs)

**Purpose.** Whatever goes wrong, clients get one predictable format, the logs get the full exception, and nothing internal leaks.

**When to use.** To understand the mechanism, or when you need control that the built-in handler does not give.

**Where.** Early. An exception travels outwards through the nested calls until something catches it; anything registered *before* this middleware is not protected. The three components before it are deliberately simple.

```mermaid
flowchart LR
    L["Logging<br/>sees 500"] --> E["Exception handling<br/>catches, logs, writes the error"] --> R[Routing] --> C["Controller<br/>throws"]
    C -. exception .-> R -. exception .-> E
    E -. "normal response (500)" .-> L
```

**Request and response**

```powershell
curl.exe -i "http://localhost:5080/api/diagnostics/error?kind=timeout"
```

```http
HTTP/1.1 504 Gateway Timeout
Content-Type: application/problem+json; charset=utf-8
Cache-Control: no-store

{"type":"https://tools.ietf.org/html/rfc9110#section-15.6.5","title":"Gateway Timeout","status":504,...}
```

**Details worth noticing**

- `when (!context.Response.HasStarted)`: once the response has started it is too late to change it, so the exception continues.
- A disconnected client is not an error, and is logged as information. Otherwise your alerts would go off each time somebody closes a tab.
- `WriteProblemAsync` uses `IProblemDetailsService`, so these errors have the same fields as those of controllers.
- [`ExceptionStatusCodeMapper`](../../src/MiddlewarePipeline.Api/Presentation/Diagnostics/ExceptionStatusCodeMapper.cs) is short on purpose. "Not found" is an expected result, so `ProductsController` *returns* a 404 rather than throwing.

### Compared with the built-in handler

| | This middleware | `UseExceptionHandler()` |
|---|---|---|
| Maintenance | Yours | Microsoft's |
| Metrics and diagnostics | What you add | Included |
| Status by exception | `ExceptionStatusCodeMapper` | `StatusCodeSelector` |
| Logic by exception type | Add `catch` blocks | `IExceptionHandler` |
| Full control of the flow | Yes | Limited |

**Recommendation:** use the built-in handler. For special cases, add an `IExceptionHandler`:

```csharp
public sealed class TimeoutExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not TimeoutException)
        {
            return ValueTask.FromResult(false); // Not ours: let the next handler try.
        }

        context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
        return problemDetails.TryWriteAsync(
            new ProblemDetailsContext { HttpContext = context, Exception = exception });
    }
}
```

```csharp
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TimeoutExceptionHandler>();
// ...
app.UseExceptionHandler();
```

Since .NET 10, the built-in middleware does not log exceptions that an `IExceptionHandler` reports as handled. Log them in your handler, or change this with `ExceptionHandlerOptions.SuppressDiagnosticsCallback`. See the [breaking change notice](https://learn.microsoft.com/dotnet/core/compatibility/aspnet-core/10/exception-handler-diagnostics-suppressed).

To compare both versions here, set the variable and start the API:

```powershell
$env:ExceptionHandling__UseBuiltIn = "true"
```

Status codes are the same. The built-in response has no `detail`, `instance` or `exceptionType`.

## Request timing

[`RequestTimingMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestTimingMiddleware.cs)

**Purpose.** Finds slow endpoints. Request logging records all durations at the same level; this middleware *warns* when one exceeds a threshold, and shows the time to the client.

**When to use.** Small applications, or while investigating. With a monitoring system, use the built-in `http.server.request.duration` metric, which gives percentiles per route. An average hides the one request in a hundred that takes ten seconds.

**Where.** Near the start. It measures only what comes after it.

**Request and behavior**

```powershell
curl.exe -i "http://localhost:5080/api/diagnostics/slow?delayMs=800"
```

```http
HTTP/1.1 200 OK
X-Response-Time-Ms: 808.4
```

```text
warn: Slow request: GET /api/diagnostics/slow took 808.9 ms (threshold 500 ms)
```

**Configuration**

```json
"RequestTiming": { "SlowRequestThresholdMs": 500, "IncludeResponseHeader": true }
```

**Details worth noticing**

- `Stopwatch` uses a monotonic clock. Never subtract two `DateTime.UtcNow` values to measure time: the system clock can be adjusted in between.
- `Stopwatch.GetTimestamp()` avoids creating an object per request.
- The header shows the time until the response *started*, because it is sent before the body. The log contains the total.
- Exact timings can help an attacker: a login that takes longer for existing users reveals who has an account. Consider `IncludeResponseHeader: false` for public APIs.
- The standard [`Server-Timing`](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Server-Timing) header is an alternative that browser developer tools can display.

## Maintenance mode

[`MaintenanceModeMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/MaintenanceModeMiddleware.cs)

**Purpose.** Temporarily refuses requests with 503, which tells clients "not now, try later" instead of showing them random failures.

**When to use.** Short planned windows, such as a database migration that is incompatible with the running version. With blue-green or rolling deployments you may never need it. A load balancer can do the same, even when the application is stopped.

**Where.** After CORS, so that a browser application can read the 503. Before authentication, which often needs the database that is being migrated.

**Try it.** With the API running, set `Maintenance:Enabled` to `true` in [`appsettings.json`](../../src/MiddlewarePipeline.Api/appsettings.json) and save. No restart is needed.

```powershell
curl.exe -i http://localhost:5080/api/products
```

```http
HTTP/1.1 503 Service Unavailable
Content-Type: application/problem+json; charset=utf-8
Cache-Control: no-store
Retry-After: 120

{"title":"Service temporarily unavailable","status":503,"detail":"The API is undergoing scheduled maintenance. Please try again shortly.",...}
```

`GET /health/live` still returns 200, thanks to `BypassPaths`. Otherwise the orchestrator would conclude that the process is broken and restart it in the middle of the migration. Remember to set the value back to `false`.

**Details worth noticing**

- It implements `IMiddleware` in order to receive the scoped `IOptionsSnapshot<T>` in the constructor. A conventional middleware could use `IOptionsMonitor<T>`, a singleton, as the timing middleware does. Both styles are here so that you can compare them.
- Static files are still served, because they come earlier in the pipeline. For this API that is harmless. If yours hosts a frontend, you may want the opposite.
- With several instances, each reads its own file. Use a shared configuration source to switch all of them at once.

## Security and response headers

[`RequestResponseHeaderMiddleware.cs`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs)

**Purpose.** Browsers have protections that only work if the server asks for them. These headers limit the damage when something else fails. They do not fix vulnerabilities.

| Header | Value here | Protects against |
|---|---|---|
| `X-Content-Type-Options` | `nosniff` | The browser running a "text" file as a script |
| `X-Frame-Options` | `DENY` | Clickjacking, in old browsers |
| `Referrer-Policy` | `strict-origin-when-cross-origin` | Leaking full URLs to other sites |
| `Content-Security-Policy` | See below | XSS and, through `frame-ancestors`, clickjacking |

**When to use.** If browsers can open your responses. For an API that only servers call, the benefit is small, but so is the cost.

**Where.** Before anything that produces a response. Thanks to `OnStarting`, the headers also survive error handling.

**Request and response**

```powershell
curl.exe -I http://localhost:5080/index.html
```

```http
HTTP/1.1 200 OK
Content-Type: text/html
X-Content-Type-Options: nosniff
X-Frame-Options: DENY
Referrer-Policy: strict-origin-when-cross-origin
Content-Security-Policy: default-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'
```

### A Content-Security-Policy must match the application

There is no policy that suits everybody, because it describes what *your* pages load:

| Application | Reasonable starting point |
|---|---|
| API that returns only JSON | `default-src 'none'; frame-ancestors 'none'` |
| This project: one page with its own stylesheet | `default-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` |
| SPA that calls another API | The above, plus `connect-src 'self' https://api.example.com` |
| Page with inline scripts | The above, plus a nonce: `script-src 'self' 'nonce-{random}'`, different for each response |

Too strict, and the page breaks. Too relaxed (`'unsafe-inline'`, `*`), and it protects from very little. Introduce a policy with `Content-Security-Policy-Report-Only` first: it reports violations without blocking anything.

**Not included, on purpose**

- `X-XSS-Protection`: obsolete. Browsers removed the filter, and it could itself cause vulnerabilities.
- `Public-Key-Pins` and `Expect-CT`: obsolete.
- `Strict-Transport-Security`: `UseHsts()` already sends it.

## References

- [Write custom middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/write)
- [Factory-based middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/extensibility)
- [High-performance logging](https://learn.microsoft.com/dotnet/core/extensions/high-performance-logging)
- [ASP.NET Core metrics](https://learn.microsoft.com/aspnet/core/log-mon/metrics/built-in)
- [OWASP HTTP Headers Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html)
