# 03 - Built-in middleware

**English** | [Español](../es/03-built-in-middleware.md)

Previous: [02 - Lifecycle](02-request-response-lifecycle.md) | [README](../../README.md) | Next: [04 - Custom middleware](04-custom-middleware.md)

Do not enable everything. Each middleware adds work and configuration, and should earn its place by solving a problem that you have.

| If your API... | Consider |
|---|---|
| Exists | Exception handler, HTTPS, authentication and authorization |
| Is called by a browser app on another origin | CORS |
| Is public | Rate limiting |
| Runs behind a load balancer or in Kubernetes | Health checks, [forwarded headers](#forwarded-headers) |
| Serves the same expensive data repeatedly | Output caching |
| Has no proxy or CDN that compresses | Response compression |
| Receives large JSON bodies | Request decompression |

**Contents:** [Exception handler](#exception-handler) · [HTTPS redirection](#https-redirection) · [HSTS](#hsts) · [Static files](#static-files) · [Routing](#routing) · [CORS](#cors) · [Authentication](#authentication) · [Authorization](#authorization) · [Rate limiting](#rate-limiting) · [Output caching](#output-caching) · [Response caching](#response-caching) · [Response compression](#response-compression) · [Request decompression](#request-decompression) · [Health checks](#health-checks) · [Forwarded headers](#forwarded-headers)

## Exception handler

**What it does.** Catches unhandled exceptions, logs them, clears the response and writes an error.

**When.** Always, unless you have an equivalent of your own.

```csharp
builder.Services.AddProblemDetails();
// ...
app.UseExceptionHandler();
```

**Options**

- `StatusCodeSelector` maps exceptions to status codes. This project uses it.
- `IExceptionHandler` implementations, added with `AddExceptionHandler<T>()`, handle specific exception types. They run in registration order until one returns `true`.

**Placement.** Early: it only protects what comes after it.

**Common mistakes**

- Calling `UseExceptionHandler()` without `AddProblemDetails()`, a handler path or a handler delegate. The application fails at startup.
- Expecting it to handle a 404 or 401. Those are responses, not exceptions; `UseStatusCodePages()` adds a body to them.
- Returning `exception.Message` to clients in production.

**Try it:** set `ExceptionHandling:UseBuiltIn` to `true` and call `GET /api/diagnostics/error`. [Docs](https://learn.microsoft.com/aspnet/core/fundamentals/error-handling)

## HTTPS redirection

**What it does.** Answers HTTP requests with a 307 redirect to the HTTPS address.

**When.** The application receives HTTP traffic directly. For APIs, not listening on HTTP at all is safer: the first request has already sent its token unencrypted by the time it gets the redirect.

```csharp
app.UseHttpsRedirection();
```

**Options.** `HttpsPort` and `RedirectStatusCode`, through `AddHttpsRedirection()`. The default 307 is temporary. Use 308 only when you are sure, because browsers remember it.

**Placement.** Before static files and anything that returns content.

**Common mistakes**

- A redirect loop behind a proxy that terminates TLS: the application sees HTTP every time. Configure [forwarded headers](#forwarded-headers).
- Ignoring the `Failed to determine the https port for redirect` warning in production. It means that nothing is being redirected.

**Try it:** run the `https` profile and call `http://localhost:5080/api/products`. [Docs](https://learn.microsoft.com/aspnet/core/security/enforcing-ssl)

## HSTS

**What it does.** Sends `Strict-Transport-Security`, after which the browser uses HTTPS for that domain without trying HTTP first.

**When.** Production sites visited by browsers. Other HTTP clients ignore the header.

```csharp
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365)); // The default is 30 days.
// ...
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
```

**Options.** `MaxAge`, `IncludeSubDomains`, `Preload` and `ExcludedHosts`, which contains `localhost` by default.

**Placement.** Before HTTPS redirection. The header is only sent on HTTPS responses.

**Common mistakes**

- Starting with a long `MaxAge`. Browsers remember it, so you cannot simply go back. Begin with a short value and increase it.
- `IncludeSubDomains` while some subdomain still needs HTTP.

[Docs](https://learn.microsoft.com/aspnet/core/security/enforcing-ssl)

## Static files

**What it does.** If the path matches a file in `wwwroot`, sends it and short-circuits.

**When.** The application hosts a frontend, images or documentation. A pure API does not need it.

```csharp
app.UseStaticFiles();
```

**Options.** `RequestPath`, `FileProvider` to serve another folder, and `OnPrepareResponse` to set cache headers.

**Placement.** Before routing and authentication, so that public files are cheap. After compression and security headers, so that they apply to files too.

**Common mistakes**

- Putting private files in `wwwroot`. They are public. Serve protected files from a controller action with `[Authorize]`.
- Serving user uploads from the same origin as the application, which invites XSS.

**Alternative.** `app.MapStaticAssets()` (since .NET 9) serves files known at build time as endpoints, precompressed and with fingerprinted names. Prefer it for assets that ship with your application. `UseStaticFiles()` remains right for files that appear at run time.

**Try it:** `GET /index.html`. [Docs](https://learn.microsoft.com/aspnet/core/fundamentals/static-files)

## Routing

**What it does.** `UseRouting()` selects the endpoint for the URL. The endpoint executes at the end of the pipeline.

**When.** Always with controllers. `WebApplication` adds it at the start if you do not call it. Call it yourself to control its position.

```csharp
app.UseRouting();
// Components that depend on the endpoint go here.
app.MapControllers();
```

**Options.** `AddRouting(options => options.LowercaseUrls = true)`; route constraints such as `{id:int}`.

**Placement.** After what does not need the endpoint (static files). Before what does (CORS, rate limiting, authorization, output caching).

**Common mistakes**

- Rewriting the path (`UseRewriter`, `UsePathBase`) after routing has already matched.
- Reading `context.GetEndpoint()` before `UseRouting()`. It is `null`.

**Try it:** `GET /api/diagnostics` shows the selected endpoint. [Docs](https://learn.microsoft.com/aspnet/core/fundamentals/routing)

## CORS

**What it does.** Tells **browsers** which other origins may read responses from this API, and answers their preflight (`OPTIONS`) requests.

**When.** A frontend on one origin (`https://app.example.com`) calls an API on another (`https://api.example.com`). Scheme, host and port all count.

```csharp
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins("https://app.example.com")
    .WithMethods("GET", "POST")
    .WithHeaders("Content-Type", "X-Api-Key")
    .WithExposedHeaders("X-Correlation-ID")));
// ...
app.UseCors();
```

**Options.** `WithExposedHeaders` is easy to forget: without it, JavaScript cannot read your custom response headers. `SetPreflightMaxAge` reduces the number of preflight requests. Named policies are applied with `[EnableCors("name")]`.

**Placement.** After routing, so that `[EnableCors]` works. Before anything that can reject a request. A preflight request has no credentials, so authorization would refuse it, and a 401 or 503 without CORS headers is shown by the browser as a confusing CORS error.

**Common mistakes**

- Thinking that CORS protects the API. It does not block requests: `curl` ignores it, and even for a disallowed origin the action runs and only the *browser* hides the result. Protection comes from authentication.
- A trailing slash in the origin. `https://app.example.com/` never matches.
- `AllowAnyOrigin()` with `AllowCredentials()`, which is invalid and throws an exception.

**Try it:** send `Origin: http://localhost:5173`, then another origin, and compare the headers. [Docs](https://learn.microsoft.com/aspnet/core/security/cors)

## Authentication

**What it does.** Runs the default scheme's handler and sets `HttpContext.User`. It **does not reject anybody**: a request without valid credentials continues as anonymous.

**When.** Whenever some endpoint needs to know who is calling.

```csharp
builder.Services.AddAuthentication(DemoApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoApiKeyAuthenticationHandler>(
        DemoApiKeyAuthenticationHandler.SchemeName, configureOptions: null);
// ...
app.UseAuthentication();
```

This project uses a small [API key handler](../../src/MiddlewarePipeline.Api/Presentation/Authentication/DemoApiKeyAuthenticationHandler.cs) so that it works without external services. A real API would normally use `AddJwtBearer()` from the `Microsoft.AspNetCore.Authentication.JwtBearer` package, with an identity provider. The pipeline stays the same.

**Options.** They belong to each scheme. For JWT: authority, audience and token validation.

**Placement.** Before authorization and before anything that reads `HttpContext.User`.

**Common mistakes**

- Writing a middleware that validates tokens. Use or write an authentication *handler*, which integrates with `[Authorize]`, multiple schemes and correct 401/403 responses.
- Reading `HttpContext.User` in a component placed before this one.

**Try it:** `GET /api/secure/profile` with and without `X-Api-Key: demo-reader-key`. [Docs](https://learn.microsoft.com/aspnet/core/security/authentication/)

## Authorization

**What it does.** Compares the user with the endpoint's `[Authorize]` requirements. The result is 401 if the caller is anonymous and 403 if they are known but not allowed.

**When.** With authentication.

```csharp
builder.Services.AddAuthorization();
// ...
app.UseAuthentication();
app.UseAuthorization();
```

**Options.** Policies: `AddAuthorizationBuilder().AddPolicy("CanRefund", policy => policy.RequireClaim("permission", "refund"))`. Consider a `FallbackPolicy` that requires authentication for every endpoint without an attribute. Forgetting `[Authorize]` is then harmless.

**Placement.** After routing **and** authentication.

**Common mistakes**

- Calling it before `UseRouting()`. Protected endpoints then fail with `Endpoint ... contains authorization metadata, but a middleware was not found that supports authorization`.
- Checking only the role and not the data. "May user 5 see order 12?" is a question for resource-based authorization in your code.

**Try it:** `GET /api/secure/admin` with each key. [Docs](https://learn.microsoft.com/aspnet/core/security/authorization/introduction)

## Rate limiting

**What it does.** Limits how many requests a client can make, and rejects the rest.

**When.** Public APIs, login endpoints and expensive operations.

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("per-client", context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromSeconds(10) }));
});
// ...
app.UseRateLimiter();
```

**Options**

| Algorithm | Behavior | Good for |
|---|---|---|
| Fixed window | N per period. Allows a burst at the boundary between two periods | Simple limits |
| Sliding window | Smooths out that burst | Public APIs |
| Token bucket | Allows short bursts while limiting the average | Interactive clients |
| Concurrency | N at the same time | Expensive operations |

`GlobalLimiter` covers all endpoints. `OnRejected` customizes the response; here it adds `Retry-After` and Problem Details.

**Placement.** After routing if you use `[EnableRateLimiting]`. After authentication to count per user; before it to protect the authentication step itself.

**Common mistakes**

- Forgetting `UseRateLimiter()`. The attribute is then ignored without any error or warning.
- Keeping the default rejection status, which is 503 instead of 429.
- Using one shared counter (`AddFixedWindowLimiter("name", ...)`) and expecting one per client. A single client can then block everybody. Partition as above.
- Partitioning by IP behind a proxy without forwarded headers: all clients look like one.
- Forgetting that counters live in memory. With three instances, the real limit is up to three times higher. Use the gateway for exact global limits and for DDoS protection.

**Try it:** call `GET /api/diagnostics/rate-limited` six times within ten seconds. [Docs](https://learn.microsoft.com/aspnet/core/performance/rate-limit)

## Output caching

**What it does.** Stores responses on the server and replays them without running the action. The **server** decides; clients cannot bypass it.

**When.** Responses that are expensive, requested often and the same for many callers.

```csharp
builder.Services.AddOutputCache();
// ...
app.UseOutputCache();
```

```csharp
[HttpGet("output")]
[OutputCache(Duration = 10)]
public ActionResult<GeneratedAtResponse> CachedByServer() => /* ... */;
```

**Options.** `Duration`; `VaryByQueryKeys`, `VaryByHeaderNames` and `VaryByRouteValueNames`; `Tags`, to invalidate with `IOutputCacheStore.EvictByTagAsync`; Redis storage, to share the cache between instances.

**Placement.** After CORS, and after authentication and authorization.

**Common mistakes**

- Expecting authenticated responses to be cached. By default only `GET` and `HEAD` requests with a 200 response are, without cookies being set and without authentication. That default prevents leaking one user's data to another; be very careful when overriding it.
- Forgetting a `VaryBy` for something that changes the response, such as a language header.

**Try it:** call `GET /api/caching/output` twice. `generatedAt` does not change, and the second response has an `Age` header. [Docs](https://learn.microsoft.com/aspnet/core/performance/caching/output)

## Response caching

**What it does.** Implements standard HTTP caching. It stores responses only if their `Cache-Control` header allows it, and respects what the client asks for.

**When.** Less often than you may think. The *headers* are valuable, since browsers and CDNs use them, and `[ResponseCache]` sends them **without** this middleware. Add the middleware only if you also want a copy in the server's memory under HTTP rules.

```csharp
builder.Services.AddResponseCaching();
// ...
app.UseResponseCaching();
```

```csharp
[HttpGet("response")]
[ResponseCache(Duration = 10, Location = ResponseCacheLocation.Any)]
public ActionResult<GeneratedAtResponse> CachedByHeaders() => /* ... */;
```

| | Output caching | Response caching |
|---|---|---|
| Who decides | Server | HTTP headers |
| Can the client bypass it? | No | Yes, with `Cache-Control: no-cache` |
| Can you invalidate it? | Yes, by tag | No |
| Stored in browsers and CDNs | No | Yes, thanks to the headers |

**Options.** `MaximumBodySize`, `SizeLimit` and `UseCaseSensitivePaths`.

**Placement.** After CORS. This project enables it through `UseWhen` for a single path, only to allow a comparison. Choose one of the two in a real application.

**Common mistakes**

- `Location = Any` on personal data, which allows shared proxies to store it.
- Testing with a browser's reload button. It sends `Cache-Control: no-cache` or `max-age=0` and seems to prove that the cache does not work.

**Try it:** call `GET /api/caching/response` twice, and then with `Cache-Control: no-cache`. [Docs](https://learn.microsoft.com/aspnet/core/performance/caching/middleware)

## Response compression

**What it does.** Compresses the body with Brotli or gzip if the client sends `Accept-Encoding`.

**When.** The application is directly exposed. Nginx, IIS and CDNs usually do it better.

```csharp
builder.Services.AddResponseCompression();
// ...
app.UseResponseCompression();
```

**Options.** `EnableForHttps`, `MimeTypes`, and the compression level of each provider.

**Placement.** Before anything that writes a body that you want compressed.

**Common mistakes**

- Wondering why nothing is compressed over HTTPS. It is off by default because of the [CRIME and BREACH attacks](https://en.wikipedia.org/wiki/BREACH), which guess secrets from the size of compressed responses. Turn it on only if responses never mix secrets with input controlled by others.
- Compressing images or ZIP files. They are already compressed.

**Try it** (over HTTP): `GET /api/products` with `Accept-Encoding: br`. [Docs](https://learn.microsoft.com/aspnet/core/performance/response-compression)

## Request decompression

**What it does.** Decompresses request bodies that have a `Content-Encoding` header, so that model binding works as usual.

**When.** Clients send large bodies: bulk imports, telemetry.

```csharp
builder.Services.AddRequestDecompression();
// ...
app.UseRequestDecompression();
```

**Options.** `DecompressionProviders`, to add formats. Brotli, deflate and gzip are included.

**Placement.** Before anything reads the body. After routing, so that it can apply the endpoint's `[RequestSizeLimit]` to the decompressed data. Here it is also after authorization, to avoid spending CPU on callers without access.

**Common mistakes**

- Raising or disabling size limits. A small compressed file can expand to gigabytes (a "zip bomb"), and the limit on decompressed data is your protection.

**Try it** in Bash:

```bash
echo '{"name":"Desk lamp","price":12.5}' | gzip | curl -i http://localhost:5080/api/products \
  -H "Content-Type: application/json" -H "Content-Encoding: gzip" --data-binary @-
```

[Docs](https://learn.microsoft.com/aspnet/core/fundamentals/middleware/request-decompression)

## Health checks

**What it does.** Reports whether the application can work, for load balancers, Kubernetes and monitoring.

**When.** Any deployed service.

```csharp
builder.Services.AddHealthChecks()
    .AddCheck<ProductRepositoryHealthCheck>("product-repository", tags: ["ready"]);
// ...
app.UseHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.UseHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
```

| Probe | Question | If it fails |
|---|---|---|
| Liveness | Does the process respond? | It is restarted |
| Readiness | Can it serve requests now? | It receives no traffic for the moment |

**Options.** `Predicate` selects checks, `ResultStatusCodes` maps results to status codes (by default `Unhealthy` is 503, and `Degraded` is 200), and `ResponseWriter` formats the output.

**Placement.** As middleware: before authentication and rate limiting. Alternatively, `app.MapHealthChecks("/health")` registers an *endpoint*, which Microsoft recommends if you need per-endpoint features such as `.RequireAuthorization()` or `.RequireHost()`. This project uses the middleware version because its position in the pipeline is easier to see.

**Common mistakes**

- Checking the database in the *liveness* probe. A short database outage then restarts all instances and makes things worse.
- Publishing details, such as connection errors or versions, to the internet.

**Try it:** `GET /health/live` and `GET /health/ready`. [Docs](https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks)

## Forwarded headers

Not enabled here, because this project runs without a proxy, but you will need it in most deployments. Behind a reverse proxy, the connection comes from the *proxy*: `RemoteIpAddress` is the proxy's address and `Request.Scheme` is often `http`. That breaks HTTPS redirection, rate limiting by IP and generated links.

```csharp
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Add(IPAddress.Parse("10.0.0.10")); // Your proxy.
});
// ...
app.UseForwardedHeaders(); // At the very start of the pipeline.
```

**Only trust known proxies.** Anybody can send `X-Forwarded-For`. If you accept it from any source, clients can choose their own IP address. [Docs](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer)
