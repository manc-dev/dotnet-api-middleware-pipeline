using MiddlewarePipeline.Api.Domain.Products;

namespace MiddlewarePipeline.Api.Application.Products;

/// <summary>
/// Lo que la aplicación necesita del almacenamiento. La interfaz pertenece a esta capa e Infrastructure
/// la implementa, así que la dependencia apunta hacia dentro.
/// </summary>
public interface IProductRepository
{
    IReadOnlyList<Product> GetAll();

    Product? Find(int id);

    int NextId();

    void Add(Product product);
}
