using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MiddlewarePipeline.Api.Tests;

/// <summary>Orden de ejecución, ramificación y los middleware integrados.</summary>
public sealed class PipelineTests
{
    [Fact]
    public async Task Middleware_RunsInOrderOnTheWayIn_AndInReverseOnTheWayOut()
    {
        await using var factory = new ApiFactory();

        await factory.CreateClient().GetStringAsync("/api/diagnostics/pipeline-order");

        Assert.Equal(
            [
                "[A] request in", "[B] request in", "[C] request in",
                "[Controller] action executing",
                "[C] response out", "[B] response out", "[A] response out",
            ],
            StepsIn(factory));
    }

    [Fact]
    public async Task ShortCircuiting_SkipsEverythingFurtherIn()
    {
        await using var factory = new ApiFactory();

        await factory.CreateClient().GetStringAsync("/api/diagnostics/pipeline-order?stopAt=B");

        Assert.Equal(
            ["[A] request in", "[B] request in", "[B] SHORT-CIRCUIT, next() is not called", "[A] response out"],
            StepsIn(factory));
    }

    [Theory]
    [InlineData("/demos/run", "Handled by Run. The pipeline ends here.\n")]
    [InlineData("/demos/map", "PathBase: /demos/map\nPath: \n")]
    [InlineData("/demos/map/nested/x", "PathBase: /demos/map/nested\nPath: /x\n")]
    public async Task RunAndMap(string path, string expected)
    {
        await using var factory = new ApiFactory();
        Assert.Equal(expected, await factory.CreateClient().GetStringAsync(path));
    }

    [Fact]
    public async Task Use_WrapsTheRestOfTheBranch()
    {
        await using var factory = new ApiFactory();

        var body = await factory.CreateClient().GetStringAsync("/demos/use");

        Assert.Equal("12345", string.Concat(body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line[0])));
    }

    [Fact]
    public async Task MapWhen_ReplacesTheController_WhileUseWhenRejoins()
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();

        var useWhen = await client.GetAsync("/api/branching?useWhen=true");
        client.DefaultRequestHeaders.Add("X-Demo-Branch", "mapwhen");
        var mapWhen = await client.GetStringAsync("/api/branching");

        Assert.True(useWhen.Headers.Contains("X-Demo-UseWhen"));
        Assert.Contains("Answered by the controller", await useWhen.Content.ReadAsStringAsync());
        Assert.Contains("Answered by the MapWhen branch", mapWhen);
    }

    [Theory]
    [InlineData("/api/secure/profile", null, HttpStatusCode.Unauthorized)]
    [InlineData("/api/secure/profile", "wrong-key", HttpStatusCode.Unauthorized)]
    [InlineData("/api/secure/profile", "demo-reader-key", HttpStatusCode.OK)]
    [InlineData("/api/secure/admin", "demo-reader-key", HttpStatusCode.Forbidden)]
    [InlineData("/api/secure/admin", "demo-admin-key", HttpStatusCode.OK)]
    public async Task AuthenticationAndAuthorization(string path, string? apiKey, HttpStatusCode expected)
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();
        if (apiKey is not null)
        {
            client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        }

        Assert.Equal(expected, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task RateLimiter_RejectsTheSixthRequest_AndCountsEachUserSeparately()
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/diagnostics/rate-limited")).StatusCode);
        }

        var rejected = await client.GetAsync("/api/diagnostics/rate-limited");
        client.DefaultRequestHeaders.Add("X-Api-Key", "demo-reader-key");
        var otherUser = await client.GetAsync("/api/diagnostics/rate-limited");

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.NotNull(rejected.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, otherUser.StatusCode);
    }

    [Theory]
    [InlineData("/api/caching/output")]
    [InlineData("/api/caching/response")]
    public async Task Caching_ReplaysTheBody_ButNotTheCorrelationId(string path)
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();

        var first = await client.GetAsync(path);
        var second = await client.GetAsync(path);

        Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.NotNull(second.Headers.Age);
        Assert.NotEqual(
            first.Headers.GetValues("X-Correlation-ID").Single(),
            second.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Theory]
    [InlineData("/api/secure/profile", HttpStatusCode.Unauthorized)]
    [InlineData("/api/diagnostics/error", HttpStatusCode.InternalServerError)]
    public async Task Cors_HeadersArePresentOnErrors_SoBrowsersCanReadThem(string path, HttpStatusCode expected)
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", "http://localhost:5173");

        var response = await client.GetAsync(path);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("http://localhost:5173", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Compression_WorksInBothDirections()
    {
        await using var factory = new ApiFactory();
        var client = factory.CreateClient();

        using var buffer = new MemoryStream();
        await using (var gzip = new GZipStream(buffer, CompressionMode.Compress, leaveOpen: true))
        {
            await gzip.WriteAsync(Encoding.UTF8.GetBytes("""{"name":"Desk lamp","price":12.5}"""));
        }

        var content = new ByteArrayContent(buffer.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        content.Headers.ContentEncoding.Add("gzip");
        var created = await client.PostAsync("/api/products", content);

        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("br");
        var compressed = await client.GetAsync("/api/products");

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("br", compressed.Content.Headers.ContentEncoding.Single());
    }

    [Fact]
    public async Task HttpsRedirectionAndHsts_AreActive_WhenAnHttpsPortIsKnown()
    {
        await using var factory = new ApiFactory("Production", ("https_port", "443"));
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://api.example.com"),
        });

        var redirect = await client.GetAsync("/api/products");
        // HSTS ignora las peticiones HTTP planas y también localhost; de ahí la dirección example.com.
        var secure = await client.GetAsync("https://api.example.com/api/products");

        Assert.Equal(HttpStatusCode.TemporaryRedirect, redirect.StatusCode);
        Assert.Equal("https://api.example.com/api/products", redirect.Headers.Location?.ToString());
        Assert.True(secure.Headers.Contains("Strict-Transport-Security"));
    }

    private static string[] StepsIn(ApiFactory factory) =>
        [.. factory.Logs.Entries.Select(entry => entry.Message).Where(message => message.StartsWith('['))];
}
