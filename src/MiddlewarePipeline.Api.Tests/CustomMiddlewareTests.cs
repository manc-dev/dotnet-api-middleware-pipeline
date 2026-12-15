using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace MiddlewarePipeline.Api.Tests;

public sealed class CustomMiddlewareTests
{
    private const string CorrelationHeader = "X-Correlation-ID";

    [Fact]
    public async Task CorrelationId_IsPropagated_WhenTheClientSendsAGuid()
    {
        await using var factory = new ApiFactory();
        var id = Guid.NewGuid().ToString();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(CorrelationHeader, id);

        var response = await client.GetAsync("/api/diagnostics/correlation-id");

        Assert.Equal(id, response.Headers.GetValues(CorrelationHeader).Single());
        Assert.Contains(id, await response.Content.ReadAsStringAsync());
        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Message == "Reading the correlation id in the controller" && entry.Scopes.Contains(id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public async Task CorrelationId_IsGenerated_WhenMissingOrInvalid(string? incoming)
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();
        if (incoming is not null)
        {
            client.DefaultRequestHeaders.Add(CorrelationHeader, incoming);
        }

        var response = await client.GetAsync("/api/products");

        Assert.True(Guid.TryParse(response.Headers.GetValues(CorrelationHeader).Single(), out _));
    }

    [Fact]
    public async Task RequestLogging_WritesMethodPathAndFinalStatus_ButNotTheQueryString()
    {
        await using var factory = new ApiFactory();

        await factory.CreateClient().GetAsync("/api/diagnostics/error?token=secret");

        // 500, no una excepción: el logging se registra fuera del manejo de excepciones.
        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Message.StartsWith("HTTP GET /api/diagnostics/error responded 500 in"));
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains("secret"));
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task ExceptionHandling_HidesDetailsInProduction_WithEitherImplementation(string useBuiltIn)
    {
        await using var factory = new ApiFactory("Production", ("ExceptionHandling:UseBuiltIn", useBuiltIn));

        var response = await factory.CreateClient().GetAsync("/api/diagnostics/error");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain("db.internal", body);

        // La cabecera se puso mediante OnStarting, así que sobrevivió a que se limpiara la respuesta.
        var id = response.Headers.GetValues(CorrelationHeader).Single();
        Assert.Equal(id, JsonDocument.Parse(body).RootElement.GetProperty("correlationId").GetString());
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task ExceptionHandling_MapsTimeoutsTo504_WithEitherImplementation(string useBuiltIn)
    {
        await using var factory = new ApiFactory(settings: ("ExceptionHandling:UseBuiltIn", useBuiltIn));

        var response = await factory.CreateClient().GetAsync("/api/diagnostics/error?kind=timeout");

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
    }

    [Fact]
    public async Task ExceptionHandling_LogsTheException_AndShowsDetailsInDevelopment()
    {
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync("/api/diagnostics/error");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Contains("db.internal", body);
        Assert.Contains(factory.Logs.Entries, entry =>
            entry is { Level: LogLevel.Error, Exception: InvalidOperationException });
    }

    [Fact]
    public async Task RequestTiming_AddsTheHeader_AndWarnsAboutSlowRequests()
    {
        await using var factory = new ApiFactory(settings: ("RequestTiming:SlowRequestThresholdMs", "50"));

        var response = await factory.CreateClient().GetAsync("/api/diagnostics/slow?delayMs=100");

        Assert.True(response.Headers.Contains("X-Response-Time-Ms"));
        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Level == LogLevel.Warning && entry.Message.StartsWith("Slow request: GET /api/diagnostics/slow"));
    }

    [Fact]
    public async Task MaintenanceMode_Returns503_ExceptForHealthChecks()
    {
        await using var factory = new ApiFactory(settings: ("Maintenance:Enabled", "true"));
        var client = factory.CreateClient();

        var blocked = await client.GetAsync("/api/products");
        var health = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, blocked.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(120), blocked.Headers.RetryAfter?.Delta);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Theory]
    [InlineData("/api/products")]
    [InlineData("/index.html")]
    [InlineData("/api/diagnostics/error")]
    [InlineData("/does-not-exist")]
    public async Task SecurityHeaders_AreOnEveryKindOfResponse(string path)
    {
        await using var factory = new ApiFactory();

        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.True(response.Headers.Contains("Referrer-Policy"));
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
    }

    [Fact]
    public async Task Products_AreValidatedAndCreated()
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();

        var invalid = await client.PostAsJsonAsync("/api/products", new { name = "", price = 0 });
        var created = await client.PostAsJsonAsync("/api/products", new { name = "Webcam", price = 59.90m });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(created.Headers.Location)).StatusCode);
    }
}
