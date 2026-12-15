# Ejemplos

[English](README.md) | **Español**

[`requests.http`](requests.http) contiene una petición para cada demostración de este repositorio.

1. Arranca la API desde la carpeta `src`: `dotnet run --project MiddlewarePipeline.Api`
2. Abre `requests.http` en Visual Studio, Rider o VS Code (con la extensión [REST Client](https://marketplace.visualstudio.com/items?itemName=humao.rest-client)).
3. Pulsa «Send request» encima de cualquier petición, con la consola de la API a la vista.

## Experimentos

Cambia el código y predice el resultado antes de ejecutarlo.

| Cambio | Pregunta |
|---|---|
| Intercambia A y C en [`PipelineDemoExtensions.cs`](../src/MiddlewarePipeline.Api/Presentation/Extensions/PipelineDemoExtensions.cs) | ¿En qué orden escriben ahora en el log? |
| Mueve `UseRequestLogging()` detrás del bloque de gestión de excepciones en [`Program.cs`](../src/MiddlewarePipeline.Api/Program.cs) | ¿Qué registra ahora `GET /api/diagnostics/error`? ¿Aparece el código de estado? |
| Comenta `app.UseRateLimiter()` | ¿Algo te avisa de que el límite ha desaparecido? |
| Mueve `app.UseAuthorization()` antes de `app.UseRouting()` | ¿Qué devuelve `GET /api/secure/profile` y por qué? |
| Pon `Maintenance:Enabled` a `true` con la API en marcha | ¿Qué URLs siguen funcionando? |

Después de cada cambio, ejecuta `dotnet test` en `src`. Los tests que fallen te dirán qué protegía ese orden.
