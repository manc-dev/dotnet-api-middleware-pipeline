using MiddlewarePipeline.Api.Application.Products;

namespace MiddlewarePipeline.Api.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IProductService, ProductService>();

        return services;
    }
}
