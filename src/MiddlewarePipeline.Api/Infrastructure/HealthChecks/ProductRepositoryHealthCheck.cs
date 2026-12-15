using Microsoft.Extensions.Diagnostics.HealthChecks;
using MiddlewarePipeline.Api.Application.Products;

namespace MiddlewarePipeline.Api.Infrastructure.HealthChecks;

/// <summary>
/// Comprobación de readiness. Una aplicación real comprobaría aquí una base de datos o un message broker, con un timeout corto.
/// </summary>
public sealed class ProductRepositoryHealthCheck(IProductRepository repository) : IHealthCheck
{
    /// <summary>Las comprobaciones con este tag deciden si la aplicación está lista para recibir tráfico.</summary>
    public const string ReadyTag = "ready";

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(repository.GetAll().Count > 0
            ? HealthCheckResult.Healthy("The product repository contains data.")
            : HealthCheckResult.Degraded("The product repository is empty."));
}
