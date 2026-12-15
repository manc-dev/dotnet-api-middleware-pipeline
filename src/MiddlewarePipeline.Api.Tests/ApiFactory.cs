using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MiddlewarePipeline.Api.Tests;

/// <summary>
/// Ejecuta el Program.cs real, con todo su pipeline, en memoria. Cada test crea su propia instancia, así que
/// los rate limits y las cachés nunca se comparten entre tests.
/// </summary>
public sealed class ApiFactory(
    string environment = "Development",
    params (string Key, string Value)[] settings) : WebApplicationFactory<Program>
{
    public LogCollector Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);

        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(Logs));
    }
}
