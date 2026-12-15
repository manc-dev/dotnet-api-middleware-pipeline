using System.ComponentModel.DataAnnotations;

namespace MiddlewarePipeline.Api.Presentation.Contracts;

/// <summary>
/// Lo que envían los clientes. [ApiController] valida estos atributos después del model binding y devuelve un 400
/// automáticamente. Es validación a nivel de endpoint, y por eso no se implementa como middleware.
/// </summary>
public sealed record CreateProductRequest(
    [Required, StringLength(100, MinimumLength = 2)] string Name,
    [Range(0.01, 1_000_000, ErrorMessage = "Price must be between 0.01 and 1000000.")] decimal Price);
