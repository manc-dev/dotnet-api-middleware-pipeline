namespace MiddlewarePipeline.Api.Presentation.Diagnostics;

/// <summary>
/// Registra los pasos de UNA petición. Se registra como scoped, así que los middleware y el controlador que atienden
/// la misma petición comparten instancia, mientras que las peticiones concurrentes nunca ven los pasos de las demás.
/// </summary>
public sealed class PipelineTrace
{
    private readonly List<string> _steps = [];

    public IReadOnlyList<string> Steps => _steps;

    public void Add(string step) => _steps.Add(step);
}
