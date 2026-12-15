using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using MiddlewarePipeline.Api.Presentation.Options;

namespace MiddlewarePipeline.Api.Presentation.Authentication;

/// <summary>
/// Un esquema de autenticación deliberadamente pequeño, para poder probar el comportamiento 401/403 sin un proveedor
/// de identidad. Las APIs reales normalmente deberían usar tokens JWT bearer u OpenID Connect.
/// </summary>
/// <remarks>
/// Esto no es un middleware. El middleware de autenticación integrado llama al handler del esquema por defecto
/// y guarda el resultado en HttpContext.User. Los nuevos tipos de credenciales se conectan aquí, no en un middleware propio.
/// </remarks>
public sealed class DemoApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IOptionsMonitor<DemoAuthenticationOptions> demoOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    public const string SchemeName = "DemoApiKey";
    public const string HeaderName = "X-Api-Key";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Sin credenciales: "NoResult" deja la petición como anónima en lugar de rechazarla.
        // La autorización decide después si este endpoint acepta llamadas anónimas.
        if (!Request.Headers.TryGetValue(HeaderName, out var providedKey))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var providedBytes = Encoding.UTF8.GetBytes(providedKey.ToString());

        foreach (var apiKey in demoOptions.CurrentValue.ApiKeys)
        {
            // Una comparación en tiempo constante no revela, por el tiempo que tarda, cuántos caracteres coincidieron.
            if (CryptographicOperations.FixedTimeEquals(providedBytes, Encoding.UTF8.GetBytes(apiKey.Key)))
            {
                var identity = new ClaimsIdentity(
                    [new Claim(ClaimTypes.Name, apiKey.Name), new Claim(ClaimTypes.Role, apiKey.Role)],
                    SchemeName);

                return Task.FromResult(AuthenticateResult.Success(
                    new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
            }
        }

        // El mensaje de fallo va solo a los logs y nunca debe contener la propia clave.
        return Task.FromResult(AuthenticateResult.Fail("Unknown API key."));
    }
}
