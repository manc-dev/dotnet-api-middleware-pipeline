namespace MiddlewarePipeline.Api.Domain.Products;

/// <summary>
/// Un producto. Protege sus propias reglas, así que no puede existir un producto inválido, lo cree quien lo cree:
/// un controlador, un proceso en segundo plano o un test.
/// </summary>
public sealed class Product
{
    public Product(int id, string name, decimal price, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);

        Id = id;
        Name = name;
        Price = price;
        CreatedAt = createdAt;
    }

    public int Id { get; }

    public string Name { get; }

    public decimal Price { get; }

    public DateTimeOffset CreatedAt { get; }
}
