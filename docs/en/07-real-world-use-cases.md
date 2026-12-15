# 07 - Real-world use cases

**English** | [Español](../es/07-real-world-use-cases.md)

Previous: [06 - Branching](06-branching-and-short-circuiting.md) | [README](../../README.md) | Next: [08 - Best practices](08-best-practices.md)

Each case ends with a verdict: is middleware really the best solution?

| # | Scenario | Middleware? |
|---|---|---|
| 1 | Exception handling | Yes, built-in |
| 2 | Request logging | Yes |
| 3 | Correlation ids | Yes, for half of the problem |
| 4 | Authentication and authorization | Yes, built-in |
| 5 | Rate limiting | Yes, built-in, plus the gateway |
| 6 | CORS | Yes, built-in |
| 7 | Maintenance mode | If the infrastructure cannot do it |
| 8 | Security headers | Yes, or the proxy |
| 9 | Performance monitoring | Built-in metrics first |
| 10 | IP filtering | As an additional layer |
| 11 | Request validation | **No** |
| 12 | API versioning | **No** |

## 1. Centralized exception handling

**Scenario.** A mobile app consumes your API. Some errors come as HTML, others as plain text and one shows a stack trace. The app cannot interpret them.

**Solution.** One component produces all the errors, as Problem Details. Controllers have no `try/catch`, except where they can actually *recover* from a failure, with a retry or a fallback value.

```csharp
builder.Services.AddProblemDetails();
app.UseExceptionHandler();
app.UseStatusCodePages(); // 404, 401... without an exception
```

**Verdict: middleware, the built-in one.** An MVC exception filter would miss errors that occur outside controllers. Handle expected outcomes, such as "not found", with return values. See [04](04-custom-middleware.md#global-exception-handling).

## 2. Request logging and observability

**Scenario.** "The API was slow at around three o'clock." Without a record per request, you can only guess.

**Solution.** One structured entry per request, which makes queries such as "`StatusCode >= 500` by `Path` in the last hour" possible.

**Verdict: middleware.** It covers all requests, including those that never reach a controller. Use `UseHttpLogging()` if you need headers or bodies. Logs explain *single* requests; for trends and alerts, use metrics.

## 3. Correlation ids in microservices

**Scenario.** An order fails. Orders, Payments and Stock each have thousands of log entries from that minute.

**Solution.** There are two halves. Middleware handles *incoming* requests. For *outgoing* ones you need a `DelegatingHandler`, which is like middleware for `HttpClient`:

```csharp
public sealed class CorrelationIdHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (accessor.HttpContext is { } context)
        {
            request.Headers.TryAddWithoutValidation(
                CorrelationIdMiddleware.HeaderName, context.GetCorrelationId());
        }

        return base.SendAsync(request, cancellationToken);
    }
}
```

```csharp
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<CorrelationIdHandler>();
builder.Services.AddHttpClient("payments").AddHttpMessageHandler<CorrelationIdHandler>();
```

**Verdict: middleware plus a handler.** For messages in a queue, copy the id to the message's properties. For complete distributed tracing, use OpenTelemetry.

## 4. Authentication and authorization

**Scenario.** Customers see their own orders, and support staff see everybody's.

**Solution.** Three levels, each in its place:

| Question | Where |
|---|---|
| Who is it? | Authentication middleware and a scheme handler |
| May this *type* of user call this endpoint? | Authorization middleware, `[Authorize(Policy = "...")]` |
| May *this* user see *this* order? | In the action or service, once the order is loaded |

```csharp
var result = await authorizationService.AuthorizeAsync(User, order, "CanViewOrder");
if (!result.Succeeded)
{
    return Forbid();
}
```

**Verdict: built-in middleware.** Never write your own token validation middleware. The third question cannot be answered in middleware, which does not know the order.

## 5. Rate limiting

**Scenario.** A customer's script with a bug sends 500 requests per second, and everybody else suffers.

**Solution.** Limit per customer, respond with 429 and `Retry-After`, and apply stricter limits to expensive endpoints with `[EnableRateLimiting("reports")]`.

**Verdict: built-in middleware, plus the gateway.** The middleware knows your users and plans. It cannot stop a DDoS attack: by then the traffic has already reached your server. It also counts per instance.

## 6. CORS for frontend applications

**Scenario.** The React application at `http://localhost:5173` calls the API at `http://localhost:5080`, and the browser blocks it.

**Solution.** Allow exactly that origin, and read the list from configuration, since it differs per environment:

```json
"Cors": { "AllowedOrigins": [ "https://app.example.com" ] }
```

**Verdict: built-in middleware.** Better still, avoid the problem: if a proxy serves the frontend and the API from the same origin, you do not need CORS. Writing the headers by hand goes wrong, usually with preflight requests.

## 7. Maintenance mode during deployments

**Scenario.** A migration rewrites a large table for two minutes. The old version of the code cannot work with the new schema.

**Solution.** Turn maintenance mode on, migrate, deploy and turn it off. Clients receive 503 with `Retry-After`, and health checks keep working.

**Verdict: the load balancer first, if you control it.** Middleware is a reasonable option if you do not. Best of all is not needing it, by making migrations in compatible steps: add the new column, deploy, then remove the old one.

## 8. Security headers

**Scenario.** A security review reports missing headers.

**Solution.** [`RequestResponseHeaderMiddleware`](../../src/MiddlewarePipeline.Api/Presentation/Middleware/RequestResponseHeaderMiddleware.cs), with a Content-Security-Policy that fits your frontend.

**Verdict: middleware or the reverse proxy, but only one of them.** If both send a Content-Security-Policy, the browser applies *both*, and the combination can block legitimate content. The application is the better place if the policy needs a nonce per response.

## 9. Request timing and performance monitoring

**Scenario.** You want to know which endpoints are slow, before customers tell you.

**Solution.** ASP.NET Core already publishes the `http.server.request.duration` metric, with route and status. Look at it without changing any code, using the [`dotnet-counters`](https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters) tool:

```powershell
dotnet-counters monitor -n MiddlewarePipeline.Api --counters Microsoft.AspNetCore.Hosting
```

**Verdict: built-in metrics with OpenTelemetry.** The timing middleware is useful for a simple warning in the logs or a header during development. It tells you *which* request is slow, not *why*. For that you need traces or a profiler.

## 10. IP filtering

**Scenario.** Only the office network may use `/api/admin`.

```csharp
public sealed class AdminIpFilterMiddleware(RequestDelegate next)
{
    private static readonly System.Net.IPNetwork AllowedNetwork = System.Net.IPNetwork.Parse("10.20.0.0/16");

    public Task InvokeAsync(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;

        // On dual-stack sockets, an IPv4 address arrives as ::ffff:10.20.0.5.
        if (address is { IsIPv4MappedToIPv6: true })
        {
            address = address.MapToIPv4();
        }

        if (context.Request.Path.StartsWithSegments("/api/admin")
            && (address is null || !AllowedNetwork.Contains(address)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        return next(context);
    }
}
```

**Caveats**

- An IP address is not an identity. Offices, VPNs and mobile networks share addresses. Always combine this with authentication.
- Behind a proxy, `RemoteIpAddress` is the proxy's. You need [forwarded headers](03-built-in-middleware.md#forwarded-headers) with known proxies.
- **Never** read `X-Forwarded-For` yourself. Any client can write `X-Forwarded-For: 10.20.0.5`.

**Verdict: firewall, security group or gateway first.** They reject traffic before it uses your resources. Middleware is an additional layer. If the rule covers a few actions, an authorization policy expresses it better.

## 11. Request validation

**Scenario.** "The price must be positive." Somebody suggests a validation middleware.

**Why not.** At that point there is no `CreateProductRequest` yet, only a stream of bytes. The middleware would have to read the body, find out the type, deserialize it, validate it and rewind the stream, after which MVC would do it all again. And it would have to know the rules of each endpoint.

| Kind of validation | Where |
|---|---|
| Size and protocol limits | The server: Kestrel limits, `[RequestSizeLimit]` |
| Format: required, length, range | Attributes on the DTO. `[ApiController]` returns the 400 |
| A header required by some actions | Action filter |
| Business: "there is enough stock" | Domain or service code |

```csharp
public sealed record CreateProductRequest(
    [Required, StringLength(100, MinimumLength = 2)] string Name,
    [Range(0.01, 1_000_000)] decimal Price);
```

A filter, for comparison. It can see the model state and apply to specific actions:

```csharp
public sealed class RequireTenantHeaderAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.HttpContext.Request.Headers.ContainsKey("X-Tenant-Id"))
        {
            context.ModelState.AddModelError("X-Tenant-Id", "The X-Tenant-Id header is required.");
            context.Result = new BadRequestObjectResult(new ValidationProblemDetails(context.ModelState));
        }
    }
}
```

**Try it:** `POST /api/products` with an empty name and a price of 0.

**Verdict: not middleware.**

## 12. API versioning

**Scenario.** `/api/v1/orders` and `/api/v2/orders` must coexist.

**Why not.** Choosing the code for a version is choosing an *endpoint*, and that is the job of routing. A middleware that rewrites paths or branches with `MapWhen` duplicates routing. Tools that rely on endpoint metadata, such as OpenAPI, would then describe something different from what happens.

```csharp
[ApiController]
[Route("api/v2/orders")]
public sealed class OrdersV2Controller : ControllerBase { /* ... */ }
```

For versions in a header or query string, deprecation and OpenAPI support, use the [`Asp.Versioning.Mvc`](https://github.com/dotnet/aspnet-api-versioning) package.

**Where middleware does fit:** concerns *around* versioning. For example, adding a `Sunset` header to all responses under `/api/v1`, or logging which clients still use it.

**Verdict: not middleware for the selection; perhaps for what surrounds it.**

## References

- [HTTP logging](https://learn.microsoft.com/aspnet/core/fundamentals/http-logging/)
- [Outgoing request middleware (`DelegatingHandler`)](https://learn.microsoft.com/aspnet/core/fundamentals/http-requests)
- [Resource-based authorization](https://learn.microsoft.com/aspnet/core/security/authorization/resourcebased)
- [Model validation](https://learn.microsoft.com/aspnet/core/mvc/models/validation)
- [RFC 8594: the Sunset header](https://www.rfc-editor.org/rfc/rfc8594)
