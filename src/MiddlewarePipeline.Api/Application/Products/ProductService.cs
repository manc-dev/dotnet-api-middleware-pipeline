using MiddlewarePipeline.Api.Domain.Products;

namespace MiddlewarePipeline.Api.Application.Products;

public sealed class ProductService(IProductRepository repository, TimeProvider timeProvider) : IProductService
{
    public IReadOnlyList<Product> GetAll() => repository.GetAll();

    public Product? Find(int id) => repository.Find(id);

    public Product Create(string name, decimal price)
    {
        var product = new Product(repository.NextId(), name, price, timeProvider.GetUtcNow());
        repository.Add(product);
        return product;
    }
}
