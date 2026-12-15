using System.Collections.Concurrent;
using MiddlewarePipeline.Api.Application.Products;
using MiddlewarePipeline.Api.Domain.Products;

namespace MiddlewarePipeline.Api.Infrastructure.Persistence;

/// <summary>
/// Almacenamiento de productos en memoria. Se registra como singleton para que los datos sobrevivan entre peticiones, lo que además
/// significa que muchas peticiones lo usan a la vez: de ahí el diccionario concurrente y el contador de ids atómico.
/// </summary>
public sealed class InMemoryProductRepository : IProductRepository
{
    private readonly ConcurrentDictionary<int, Product> _products = new();
    private int _lastId;

    public InMemoryProductRepository(TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();

        Add(new Product(NextId(), "Mechanical keyboard", 89.90m, now));
        Add(new Product(NextId(), "Wireless mouse", 34.50m, now));
        Add(new Product(NextId(), "USB-C dock", 129.00m, now));
    }

    public IReadOnlyList<Product> GetAll() => [.. _products.Values.OrderBy(product => product.Id)];

    public Product? Find(int id) => _products.GetValueOrDefault(id);

    public int NextId() => Interlocked.Increment(ref _lastId);

    public void Add(Product product) => _products[product.Id] = product;
}
