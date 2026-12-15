# ASP.NET Core Middleware Pipeline

**English** | [Español](README.es.md)

A runnable .NET 10 Web API for learning how the ASP.NET Core HTTP pipeline works: what middleware is, in which order it runs, how to write your own, and when *not* to.

Everything explained here exists in the code, can be called over HTTP, and is covered by integration tests. All API endpoints are controllers; there are no Minimal APIs.

From the `src` folder:

```powershell
dotnet run --project MiddlewarePipeline.Api
```

Then open <http://localhost:5080/> for an index of every endpoint and what it demonstrates.

## Contents

1. [What you will learn](#what-you-will-learn)
2. [Prerequisites](#prerequisites)
3. [Technologies](#technologies)
4. [Clone and run](#clone-and-run)
5. [Project structure](#project-structure)
6. [What is middleware?](#what-is-middleware)
7. [How the pipeline works](#how-the-pipeline-works)
8. [Request and response flow](#request-and-response-flow)
9. [Execution order](#execution-order)
10. [Short-circuiting](#short-circuiting)
11. [Use, Run and Map](#use-run-and-map)
12. [Built-in middleware](#built-in-middleware)
13. [Custom middleware](#custom-middleware)
14. [Conventional middleware vs IMiddleware](#conventional-middleware-vs-imiddleware)
15. [Dependency injection in middleware](#dependency-injection-in-middleware)
16. [Exception handling](#exception-handling)
17. [Registration and extension methods](#registration-and-extension-methods)
18. [Real-world use cases](#real-world-use-cases)
19. [Common mistakes and best practices](#common-mistakes-and-best-practices)
20. [Tests](#tests)
21. [References](#references)

## What you will learn

- Follow a request through the pipeline and back, and predict the order in which code runs.
- Choose between `Use`, `Run`, `Map`, `MapWhen` and `UseWhen`.
- Place the built-in middleware correctly, and explain *why* it goes there.
- Write conventional and factory-based (`IMiddleware`) middleware with the right service lifetimes.
- Recognize when a filter, endpoint metadata or a service is a better tool than middleware.

You should know basic C# and have seen a controller before. No previous middleware knowledge is needed.

### Detailed guides

This README covers the whole subject. Each guide goes deeper into one part:

| Guide | Read it to |
|---|---|
| [01 - Fundamentals](docs/en/01-middleware-fundamentals.md) | Understand `RequestDelegate`, chaining and `HttpContext` |
| [02 - Request/response lifecycle](docs/en/02-request-response-lifecycle.md) | Follow one request step by step, including when headers are sent |
| [03 - Built-in middleware](docs/en/03-built-in-middleware.md) | Look up options, placement and mistakes for each built-in middleware |
| [04 - Custom middleware](docs/en/04-custom-middleware.md) | See how the six middleware classes here work |
| [05 - Middleware order](docs/en/05-middleware-order.md) | Learn the reasons behind the order, and what breaks when it is wrong |
| [06 - Branching and short-circuiting](docs/en/06-branching-and-short-circuiting.md) | Split the pipeline by path or condition |
| [07 - Real-world use cases](docs/en/07-real-world-use-cases.md) | Decide whether middleware is the right solution |
| [08 - Best practices](docs/en/08-best-practices.md) | Review your own middleware against a checklist |

## Prerequisites

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). A newer SDK also works if the ASP.NET Core 10 runtime is installed. Check with `dotnet --list-sdks` and `dotnet --list-runtimes`. Run the commands from `src`: the .NET CLI looks for `global.json` in the current folder and its parents, so it ignores the file if you run them from the root.
- Any editor: Visual Studio, VS Code or Rider.
- An HTTP client: [`examples/requests.http`](examples/requests.http) (runs inside those editors) or `curl`.

## Technologies

| Technology | Used for |
|---|---|
| .NET 10 (`net10.0`), C# 14 | Runtime and language |
| ASP.NET Core controllers | All API endpoints |
| ASP.NET Core shared framework | All built-in middleware. The API has no NuGet dependencies |
| xUnit, `WebApplicationFactory` | Integration tests that run the real pipeline in memory |

## Clone and run

```powershell
git clone https://github.com/manc-dev/dotnet-api-middleware-pipeline.git
```

```powershell
cd dotnet-api-middleware-pipeline/src
```

```powershell
dotnet run --project MiddlewarePipeline.Api
```

The API listens on `http://localhost:5080`. In a second terminal:

```powershell
curl.exe -i http://localhost:5080/api/products
```

> On Windows PowerShell, `curl` is an alias for a different command, so type `curl.exe`. On macOS, Linux or PowerShell 7, `curl` works.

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

[`ProductsController`](src/MiddlewarePipeline.Api/Presentation/Controllers/ProductsController.cs) sets none of those extra headers. The middleware around it does.

**With HTTPS.** Trust the development certificate once with `dotnet dev-certs https --trust`, then:

```powershell
dotnet run --project MiddlewarePipeline.Api --launch-profile https
```

The API now also listens on `https://localhost:7080`, and requests to the HTTP address are redirected there with a 307. With the default profile there is no HTTPS port, so you will see one harmless warning: `Failed to determine the https port for redirect`.

**Less log output.** Each console entry includes its scopes (trace id, correlation id...). To hide them, for example while following the execution order:

```powershell
$env:Logging__Console__FormatterOptions__IncludeScopes = "false"
```

## Project structure

```text
├── .github/workflows/ci.yml        Builds and tests every change to main
├── docs/                           The detailed guides, in English (en) and Spanish (es)
├── examples/                       Ready-to-send HTTP requests
└── src/                            Run the dotnet commands from here
    ├── MiddlewarePipeline.slnx
    ├── global.json
    ├── MiddlewarePipeline.Api/
    │   ├── Program.cs              The pipeline, with a comment for every step. Start here
    │   ├── Domain/                 Product and its rules
    │   ├── Application/            Use cases, and the interfaces they need
    │   ├── Infrastructure/         In-memory repository, health check
    │   ├── Presentation/           Everything that knows about HTTP
    │   │   ├── Controllers/        Endpoints that make middleware behavior visible
    │   │   ├── Middleware/         The custom middleware classes
    │   │   ├── Extensions/         Use...() methods and the branching demos
    │   │   ├── Authentication/     A small API key scheme for trying 401 and 403
    │   │   ├── Contracts/          Request and response DTOs
    │   │   ├── Diagnostics/        Exception mapping, pipeline trace
    │   │   └── Options/            Strongly typed configuration
    │   └── wwwroot/                Files for the static file middleware
    └── MiddlewarePipeline.Api.Tests/
```

### Layers

Dependencies point inwards. The inner layers know nothing about HTTP, controllers or middleware:

```mermaid
flowchart LR
    P[Presentation<br/>controllers, middleware] --> A[Application<br/>use cases]
    P --> D[Domain<br/>entities]
    I[Infrastructure<br/>repository, health check] --> A
    I --> D
    A --> D
```

Middleware belongs to **Presentation**, because it works with `HttpContext`. `Program.cs` is the composition root: the only place that knows all the layers, in order to connect them.

The layers are folders in one project, which is enough for an application of this size. The compiler does not enforce the arrows, so a larger system would use one project per layer.

## What is middleware?

Middleware is a component that handles every HTTP request passing through it. Each one can:

1. Do something **before** the rest of the application runs.
2. Decide **whether** the rest runs at all.
3. Do something **after** it has run.

```csharp
app.Use(async (context, next) =>
{
    // 1. On the way in: look at context.Request.
    await next(context);   // 2. Everything registered after this component runs here.
    // 3. On the way out: context.Response.StatusCode is now known.
});
```

**Why it exists.** Logging, error handling, security headers and authentication apply to all endpoints. Repeating them in each action is tedious, and one forgotten action is a bug. Middleware puts each of these *cross-cutting concerns* in one place.

**When to use it.** When the logic depends only on HTTP (method, path, headers, status) and applies to many endpoints. When it depends on your business rules or on action arguments, it belongs elsewhere; see [real-world use cases](#real-world-use-cases).

More in [01 - Fundamentals](docs/en/01-middleware-fundamentals.md).

## How the pipeline works

A middleware is, in the end, a function of this type:

```csharp
public delegate Task RequestDelegate(HttpContext context);
```

At startup, ASP.NET Core links all registered components from last to first. Each one receives the following component as `next`, so the result is a set of nested calls rather than a flat list:

```mermaid
flowchart LR
    Client([Client]) <--> A
    subgraph A[Middleware A]
        subgraph B[Middleware B]
            subgraph C[Middleware C]
                E[[Controller action]]
            end
        end
    end
```

Two consequences explain most of the behavior you will see:

- The chain is built **once**, at startup, and reused for all requests. A middleware class is therefore normally a single shared instance.
- The component registered first is the outermost one: it sees the request **first** and the response **last**.

## Request and response flow

```mermaid
sequenceDiagram
    participant Client
    participant Outer as Correlation id, logging, timing
    participant Ex as Exception handling
    participant Routing
    participant Auth as Authentication and authorization
    participant Action as Controller action

    Client->>Outer: GET /api/products
    Outer->>Ex: next()
    Ex->>Routing: next()
    Note over Routing: Selects the endpoint
    Routing->>Auth: next()
    Note over Auth: Reads [Authorize] from the endpoint
    Auth->>Action: next()
    Action-->>Auth: Writes the response
    Auth-->>Routing: returns
    Routing-->>Ex: returns
    Ex-->>Outer: returns
    Note over Outer: Status code and duration are known. Log them
    Outer-->>Client: 200 OK
```

Routing is split in two: `UseRouting()` only *selects* the endpoint, and it *executes* at the very end. Middleware in between can act on the selected endpoint before it runs. That is how authorization, CORS and rate limiting work.

**Headers are sent with the first byte of the body.** After that, neither headers nor status code can change. Since the body has usually been written by the time `await next(context)` returns, this middleware is broken:

```csharp
app.Use(async (context, next) =>
{
    await next(context);
    context.Response.Headers["X-Late"] = "value"; // Throws if the response has already started.
});
```

Register a callback instead. It runs just before the headers are sent:

```csharp
context.Response.OnStarting(() =>
{
    context.Response.Headers["X-On-Time"] = "value";
    return Task.CompletedTask;
});
```

More in [02 - Request/response lifecycle](docs/en/02-request-response-lifecycle.md).

## Execution order

This is the most important section. Call the demo endpoint and watch the console:

```powershell
curl.exe http://localhost:5080/api/diagnostics/pipeline-order
```

Three instances of [`PipelineStepMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/PipelineStepMiddleware.cs) wrap the controller (other output omitted):

```text
[A] request in
[B] request in
[C] request in
[Controller] action executing
[C] response out
[B] response out
[A] response out
```

First in, last out. Order matters because each component relies on what ran before it, and can only affect what runs after it.

The pipeline of this project, from [`Program.cs`](src/MiddlewarePipeline.Api/Program.cs):

| # | Middleware | Why here |
|---|---|---|
| 1 | Correlation id | Every later log entry should carry the id |
| 2 | Request logging | Outside exception handling, so it logs the final status (500) |
| 3 | Request timing | Only measures what comes after it |
| 4 | Exception handling | Only catches what comes after it |
| 5 | Status code pages | Adds a body to empty errors, such as a 404 |
| 6 | Security headers | Before anything that can produce a response |
| 7-8 | HSTS, HTTPS redirection | Before doing real work over an insecure connection |
| 9 | Response compression | Before whatever writes the body |
| 10 | Static files | Public files skip everything below |
| 11 | Routing | Selects the endpoint that the next steps inspect |
| 12 | CORS | Before anything that rejects requests, so browsers can read the error |
| 13 | Maintenance mode | Before systems that may be unavailable |
| 14 | Health checks | Before authentication and rate limiting: probes need neither |
| 15 | Authentication | Establishes who is calling |
| 16 | Rate limiting | After authentication, because it counts per user |
| 17 | Authorization | Needs both the user and the endpoint |
| 18 | Request decompression | No CPU spent on bodies from callers without access |
| 19-20 | Caching | Never serve cached data to callers who may not see it |
| 21 | Teaching demos | Only act on their own paths |
| 22 | Controllers | Execute last |

**This is not a universal sequence.** Suppose you limit by IP address in order to protect an expensive authentication step: then rate limiting goes *before* authentication. Start from what each component needs to know and what it needs to protect. [05 - Middleware order](docs/en/05-middleware-order.md) works through these decisions.

## Short-circuiting

A middleware that does not call `next` ends the request right there. Ask B to do so:

```powershell
curl.exe "http://localhost:5080/api/diagnostics/pipeline-order?stopAt=B"
```

```text
[A] request in
[B] request in
[B] SHORT-CIRCUIT, next() is not called
[A] response out
```

C and the controller never ran. A still completed, because it was waiting on its own `await next(context)`.

This is normal and useful. Static files, CORS preflight, rate limiting, output caching and maintenance mode all do it. It saves work, and it guarantees that rejected requests do not reach your code.

## Use, Run and Map

| Method | What it does | Returns to the main pipeline? | Try it |
|---|---|---|---|
| `Use` | Adds a component that can call `next` | It is the main pipeline | `GET /demos/use` |
| `Run` | Adds a **terminal** component; there is no `next` | No | `GET /demos/run` |
| `Map` | Branches on a path prefix | No | `GET /demos/map/nested` |
| `MapWhen` | Branches on any condition | No | `GET /api/branching` with `X-Demo-Branch: mapwhen` |
| `UseWhen` | Adds components on a condition | **Yes**, unless the branch short-circuits | `GET /api/branching?useWhen=true` |

```csharp
app.Map("/demos/map", branch =>
{
    branch.Map("/nested", nested => nested.Run(WritePathsAsync));
    branch.Run(WritePathsAsync);
});
```

`GET /demos/use` writes one line at each stage, so the response itself shows the nesting:

```text
1. First Use, before next
2. Second Use, before next
3. Run, the end of the chain
4. Second Use, after next
5. First Use, after next
```

> **`Map` is not `MapControllers`.** `app.Map("/path", branch => ...)` splits the *middleware pipeline*. `app.MapControllers()` registers controller actions as *endpoints* for routing. The similar names are a coincidence of history.

The code is in [`PipelineDemoExtensions.cs`](src/MiddlewarePipeline.Api/Presentation/Extensions/PipelineDemoExtensions.cs), and the explanation in [06 - Branching and short-circuiting](docs/en/06-branching-and-short-circuiting.md).

## Built-in middleware

Look here before writing your own. "Optional" means: add it only when you have the problem it solves.

| Middleware | Purpose | Needed? | In this project |
|---|---|---|---|
| `UseExceptionHandler` | Error responses for unhandled exceptions | Always (or an equivalent) | `ExceptionHandling:UseBuiltIn` |
| `UseHttpsRedirection` | Redirects HTTP to HTTPS | Unless a proxy does it, or the API only listens on HTTPS | `https` profile |
| `UseHsts` | Tells browsers to always use HTTPS | Production sites opened in browsers | Outside Development |
| `UseStaticFiles` | Serves files from `wwwroot` | Optional | `GET /index.html` |
| `UseRouting` | Selects the endpoint | Added automatically; explicit here to control its position | Yes |
| `UseCors` | Lets other origins call the API from a browser | If a frontend lives on another origin | `http://localhost:5173` |
| `UseAuthentication` | Identifies the caller | If the API is not public | `GET /api/secure/profile` |
| `UseAuthorization` | Decides what the caller may do | With authentication | `GET /api/secure/admin` |
| `UseRateLimiter` | Limits requests per client | Recommended for public APIs | `GET /api/diagnostics/rate-limited` |
| `UseOutputCache` | Server-controlled response cache | Optional | `GET /api/caching/output` |
| `UseResponseCaching` | Cache driven by HTTP headers | Optional; choose this *or* output caching | `GET /api/caching/response` |
| `UseResponseCompression` | Compresses responses | If no proxy does it | `GET /api/products` |
| `UseRequestDecompression` | Accepts compressed request bodies | If clients send large bodies | `POST /api/products` |
| `UseHealthChecks` | Reports health to load balancers | Deployed services | `GET /health/live`, `GET /health/ready` |

A request without credentials, then one with insufficient permissions:

```powershell
curl.exe -i http://localhost:5080/api/secure/admin
```

```powershell
curl.exe -i http://localhost:5080/api/secure/admin -H "X-Api-Key: demo-reader-key"
```

The first returns **401** ("I do not know who you are") and the second **403** ("I know you, and you may not do this"). With `demo-admin-key` you get a 200. These keys only exist in `appsettings.Development.json`, and are not secrets.

[03 - Built-in middleware](docs/en/03-built-in-middleware.md) covers registration, options, placement and common mistakes for each.

## Custom middleware

A conventional middleware class needs a constructor that takes `RequestDelegate` and a method named `InvokeAsync`:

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

| Middleware | Purpose | Try it | Built-in alternative |
|---|---|---|---|
| [`CorrelationIdMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/CorrelationIdMiddleware.cs) | One id per request, across services | `GET /api/diagnostics/correlation-id` | W3C trace context, with OpenTelemetry |
| [`RequestLoggingMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/RequestLoggingMiddleware.cs) | One log entry per request | Any request | `UseHttpLogging()` |
| [`RequestTimingMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/RequestTimingMiddleware.cs) | Finds slow requests | `GET /api/diagnostics/slow?delayMs=800` | `http.server.request.duration` metric |
| [`GlobalExceptionHandlingMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/GlobalExceptionHandlingMiddleware.cs) | Consistent error responses | `GET /api/diagnostics/error` | `UseExceptionHandler()` |
| [`RequestResponseHeaderMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs) | Security headers | `GET /index.html` | None (only HSTS) |
| [`MaintenanceModeMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/MaintenanceModeMiddleware.cs) | 503 during maintenance | Set `Maintenance:Enabled` to `true` | None |

[04 - Custom middleware](docs/en/04-custom-middleware.md) describes purpose, placement, request and expected response for each.

## Conventional middleware vs IMiddleware

| | Conventional | `IMiddleware` |
|---|---|---|
| Contract | By convention: a public `InvokeAsync(HttpContext, ...)` | The compiler enforces the interface |
| Created | Once, at startup | Per request, by the DI container |
| Register the class in DI? | No | **Yes**, scoped or transient |
| `next` | Constructor parameter | `InvokeAsync` parameter |
| Scoped services | As `InvokeAsync` parameters | In the constructor |
| Arguments from `UseMiddleware<T>(args)` | Supported | Not supported |

**Which to choose?** Conventional by default: it is what the framework itself mostly uses, and it allocates nothing per request. Choose `IMiddleware` when several scoped dependencies make constructor injection clearer.

`MaintenanceModeMiddleware` uses `IMiddleware`, so that it can receive the scoped `IOptionsSnapshot<T>` in its constructor:

```csharp
builder.Services.AddScoped<MaintenanceModeMiddleware>(); // Without this, every request fails with a 500.
```

## Dependency injection in middleware

A conventional middleware lives as long as the application. A scoped service, such as an EF Core `DbContext`, lives for one request. Put the second in the constructor of the first, and all requests end up sharing one instance: a *captive dependency*.

```csharp
// WRONG: one DbContext shared by all requests, at the same time.
public sealed class AuditMiddleware(RequestDelegate next, AppDbContext db) { /* ... */ }

// RIGHT: resolved from the scope of the current request.
public sealed class AuditMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        await next(context);
    }
}
```

In Development the wrong version fails at startup with `Cannot resolve scoped service ... from root provider`. In **Production that check is off by default** and the application starts, so the bug appears as random concurrency errors. Run your code in Development, or in a test, before you deploy it.

[`PipelineStepMiddleware`](src/MiddlewarePipeline.Api/Presentation/Middleware/PipelineStepMiddleware.cs) shows the right version: it shares a scoped `PipelineTrace` with the controller.

## Exception handling

A `try/catch` around `next` catches everything that runs after it. That is why exception handling goes early: whatever comes before it is not protected.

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

The format is [RFC 9457 Problem Details](https://www.rfc-editor.org/rfc/rfc9457). Outside Development, `exceptionType` is gone and `detail` becomes a generic message, because exception texts can reveal host names, SQL and file paths.

### Custom or built-in?

**Prefer the built-in handler in real projects.** It is maintained, tested and extensible:

```csharp
builder.Services.AddProblemDetails();
// ...
app.UseExceptionHandler();
```

For different responses per exception type, implement `IExceptionHandler` instead of a new middleware. The custom middleware is here to show how exception handling works inside, and suits cases where you need full control. Compare both:

```powershell
$env:ExceptionHandling__UseBuiltIn = "true"
```

The [custom middleware guide](docs/en/04-custom-middleware.md#global-exception-handling) compares them in detail.

## Registration and extension methods

Follow the framework convention of one `Use...` extension method per middleware:

```csharp
public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
    app.UseMiddleware<CorrelationIdMiddleware>();
```

`Program.cs` then reads as a list of steps. Keep the calls themselves visible there. Hiding the entire pipeline behind one `UseEverything()` hides the order, which is precisely what a reader needs to see.

## Real-world use cases

| Scenario | Best solution |
|---|---|
| Centralized exception handling | Middleware: the **built-in** one |
| Request logging | Middleware |
| Correlation ids | Middleware, plus a `DelegatingHandler` for outgoing calls |
| Authentication and authorization | Built-in middleware, an authentication handler and policies |
| Rate limiting | Built-in middleware, and also the gateway |
| CORS | Built-in middleware |
| Maintenance mode | Load balancer if possible; otherwise middleware |
| Security headers | Middleware or reverse proxy |
| Performance monitoring | Built-in metrics; middleware for simple cases |
| IP filtering | Firewall first; middleware as an additional layer |
| Request validation | **Not middleware**: model validation and domain code |
| API versioning | **Not middleware**: routing and endpoint metadata |

[07 - Real-world use cases](docs/en/07-real-world-use-cases.md) explains each one with code.

## Common mistakes and best practices

| Mistake | What happens | Do this instead |
|---|---|---|
| Exception handling registered late | Earlier failures are not handled | Register it near the start |
| `UseAuthorization()` before `UseRouting()` | `[Authorize]` endpoints throw an exception | Routing, authentication, authorization |
| `[EnableRateLimiting]` without `UseRateLimiter()` | **Nothing, silently: there is no limit** | Test that the limit works |
| `app.Run(handler)` next to `MapControllers()` | It answers everything; controllers never run | Reserve `Run` for branches |
| Changing headers after `next` | Exception: the response has started | `Response.OnStarting` |
| Scoped service in a conventional constructor | Shared between requests in Production | `InvokeAsync` parameter |
| Forgetting `await` on `next(context)` | Exceptions are lost; code runs too early | Always `await` or return the task |
| Logging headers or bodies | Tokens and passwords in your logs | Log an allow-list of safe fields |
| Business rules in middleware | Hard to test and to find | Services, filters or validation |

[08 - Best practices](docs/en/08-best-practices.md) has the reasons and a review checklist.

## Tests

From the `src` folder:

```powershell
dotnet test
```

The tests start the real `Program.cs` in memory with `WebApplicationFactory`. They check execution order, short-circuiting, each custom middleware and most of the built-in ones. They are also good examples of how to test a pipeline.

The [CI workflow](.github/workflows/ci.yml) builds the solution and runs the tests on GitHub Actions, for each push to `main` and each pull request against it.

## References

**Official documentation**

- [ASP.NET Core Middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/)
- [Write custom ASP.NET Core middleware](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/write)
- [Factory-based middleware activation](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/extensibility)
- [Handle errors in ASP.NET Core](https://learn.microsoft.com/aspnet/core/fundamentals/error-handling)
- [Routing](https://learn.microsoft.com/aspnet/core/fundamentals/routing)
- [Dependency injection](https://learn.microsoft.com/aspnet/core/fundamentals/dependency-injection)
- [Filters](https://learn.microsoft.com/aspnet/core/mvc/controllers/filters)
- [Integration tests](https://learn.microsoft.com/aspnet/core/test/integration-tests)

**Standards and security**

- [RFC 9457: Problem Details for HTTP APIs](https://www.rfc-editor.org/rfc/rfc9457)
- [RFC 9110: HTTP Semantics](https://www.rfc-editor.org/rfc/rfc9110)
- [W3C Trace Context](https://www.w3.org/TR/trace-context/)
- [OWASP HTTP Headers Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/HTTP_Headers_Cheat_Sheet.html)
- [MDN: Content Security Policy](https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/CSP)
