using MiddlewarePipeline.Api.Domain.Products;

namespace MiddlewarePipeline.Api.Presentation.Contracts;

/// <summary>Lo que reciben los clientes. El modelo de dominio nunca se serializa directamente.</summary>
public sealed record ProductResponse(int Id, string Name, decimal Price)
{
    public static ProductResponse From(Product product) => new(product.Id, product.Name, product.Price);
}
