using Microsoft.AspNetCore.Mvc;
using MiddlewarePipeline.Api.Application.Products;
using MiddlewarePipeline.Api.Presentation.Contracts;

namespace MiddlewarePipeline.Api.Presentation.Controllers;

/// <summary>
/// Un controlador normal. No contiene código de logging, medición de tiempos, correlación ni try/catch, porque los
/// middleware que lo rodean se encargan de todo eso.
/// </summary>
[ApiController]
[Route("api/products")]
public sealed class ProductsController(IProductService products) : ControllerBase
{
    [HttpGet]
    public ActionResult<IReadOnlyList<ProductResponse>> GetAll() =>
        Ok(products.GetAll().Select(ProductResponse.From).ToList());

    [HttpGet("{id:int}")]
    public ActionResult<ProductResponse> GetById(int id)
    {
        // Un producto inexistente es un resultado esperado, así que es un valor de retorno normal y no una excepción.
        // Las excepciones, y el middleware de excepciones, son para situaciones que el código no puede manejar.
        return products.Find(id) is { } product
            ? ProductResponse.From(product)
            : Problem(statusCode: StatusCodes.Status404NotFound, detail: $"Product {id} does not exist.");
    }

    [HttpPost]
    public ActionResult<ProductResponse> Create(CreateProductRequest request)
    {
        // Las peticiones inválidas nunca llegan aquí: [ApiController] ya ha respondido con un 400.
        var product = products.Create(request.Name, request.Price);
        return CreatedAtAction(nameof(GetById), new { id = product.Id }, ProductResponse.From(product));
    }
}
