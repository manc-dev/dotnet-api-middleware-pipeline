using MiddlewarePipeline.Api.Domain.Products;

namespace MiddlewarePipeline.Api.Application.Products;

/// <summary>Los casos de uso de productos. Nada de aquí sabe de HTTP.</summary>
public interface IProductService
{
    IReadOnlyList<Product> GetAll();

    Product? Find(int id);

    Product Create(string name, decimal price);
}
