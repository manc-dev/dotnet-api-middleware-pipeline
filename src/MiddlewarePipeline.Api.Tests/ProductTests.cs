using MiddlewarePipeline.Api.Domain.Products;

namespace MiddlewarePipeline.Api.Tests;

/// <summary>Reglas de dominio, probadas sin HTTP ni pipeline.</summary>
public sealed class ProductTests
{
    [Theory]
    [InlineData("", 10)]
    [InlineData("  ", 10)]
    [InlineData("Webcam", 0)]
    [InlineData("Webcam", -1)]
    public void InvalidProducts_CannotBeCreated(string name, int price)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Product(1, name, price, DateTimeOffset.UnixEpoch));
    }
}
