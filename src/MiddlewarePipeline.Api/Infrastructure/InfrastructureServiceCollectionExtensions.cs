using MiddlewarePipeline.Api.Application.Products;
using MiddlewarePipeline.Api.Infrastructure.HealthChecks;
using MiddlewarePipeline.Api.Infrastructure.Persistence;

namespace MiddlewarePipeline.Api.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Singleton solo porque los datos viven en memoria. Un repositorio basado en EF Core sería scoped.
        services.AddSingleton<IProductRepository, InMemoryProductRepository>();

        services.AddHealthChecks()
            .AddCheck<ProductRepositoryHealthCheck>("product-repository", tags: [ProductRepositoryHealthCheck.ReadyTag]);

        return services;
    }
}
