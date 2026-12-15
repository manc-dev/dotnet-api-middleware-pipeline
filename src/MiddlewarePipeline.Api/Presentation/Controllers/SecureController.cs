using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiddlewarePipeline.Api.Presentation.Contracts;

namespace MiddlewarePipeline.Api.Presentation.Controllers;

/// <summary>
/// [Authorize] no hace nada por sí mismo: son metadatos asociados al endpoint. El middleware de autorización
/// los lee del endpoint elegido por el enrutamiento, y por eso debe ejecutarse después de UseRouting().
/// </summary>
[ApiController]
[Route("api/secure")]
[Authorize]
public sealed class SecureController : ControllerBase
{
    /// <summary>Cualquier clave válida. Sin ella: 401, "no sé quién eres".</summary>
    [HttpGet("profile")]
    public ActionResult<ProfileResponse> Profile() => new ProfileResponse(
        User.Identity?.Name,
        [.. User.FindAll(ClaimTypes.Role).Select(claim => claim.Value)]);

    /// <summary>Solo la clave de admin. Con la clave de lector: 403, "sé quién eres, y no puedes hacer esto".</summary>
    [HttpGet("admin")]
    [Authorize(Roles = "Admin")]
    public ActionResult<MessageResponse> Admin() => new MessageResponse($"Welcome, {User.Identity?.Name}.");
}
