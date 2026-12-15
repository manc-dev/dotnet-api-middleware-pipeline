namespace MiddlewarePipeline.Api.Presentation.Extensions;

/// <summary>
/// Demostraciones pequeñas y testeables de Use, Run, Map, MapWhen y UseWhen.
/// </summary>
/// <remarks>
/// Estas ramas existen para mostrar la mecánica del pipeline. No son la forma en que este proyecto define su API: los
/// endpoints reales son acciones de controlador registradas con app.MapControllers(). No hay que confundir ese método con
/// app.Map(), usado más abajo, que divide el pipeline de middleware por ruta y no sabe nada de controladores.
/// </remarks>
public static class PipelineDemoExtensions
{
    /// <summary>A, B y C envuelven la acción del controlador de /api/diagnostics/pipeline-order.</summary>
    public static IApplicationBuilder UseExecutionOrderDemo(this IApplicationBuilder app) =>
        app.UseWhen(
            context => context.Request.Path.StartsWithSegments("/api/diagnostics/pipeline-order"),
            branch => branch
                .UsePipelineStep("A")
                .UsePipelineStep("B")
                .UsePipelineStep("C"));

    public static IApplicationBuilder UseBranchingDemos(this IApplicationBuilder app)
    {
        // ---- Use: encadenamiento. GET /demos/use ------------------------------------------------------
        // Cada Use puede actuar antes Y después del resto del pipeline. Escribir en el body después de next() solo
        // funciona aquí porque es texto plano sin Content-Length. No hacerlo en un middleware real.
        app.Map("/demos/use", branch =>
        {
            branch.Use(async (context, next) =>
            {
                await context.Response.WriteAsync("1. First Use, before next\n");
                await next(context);
                await context.Response.WriteAsync("5. First Use, after next\n");
            });

            branch.Use(async (context, next) =>
            {
                await context.Response.WriteAsync("2. Second Use, before next\n");
                await next(context);
                await context.Response.WriteAsync("4. Second Use, after next\n");
            });

            branch.Run(context => context.Response.WriteAsync("3. Run, the end of the chain\n"));
        });

        // ---- Run: terminal. GET /demos/run ------------------------------------------------------------
        app.Map("/demos/run", branch =>
        {
            // Run no recibe "next", así que nada registrado después puede ejecutarse.
            branch.Run(context => context.Response.WriteAsync("Handled by Run. The pipeline ends here.\n"));

            branch.Use(async (context, next) =>
            {
                await context.Response.WriteAsync("You will never see this line.\n");
                await next(context);
            });
        });

        // ---- Map: rama por ruta. GET /demos/map y GET /demos/map/nested ---------------------------------
        app.Map("/demos/map", branch =>
        {
            // Las ramas se pueden anidar. "/nested" es relativo a "/demos/map".
            branch.Map("/nested", nested => nested.Run(WritePathsAsync));

            branch.Run(WritePathsAsync);
        });

        // ---- MapWhen: rama por cualquier condición, SIN volver al pipeline principal. --------------------
        // GET /api/branching con la cabecera "X-Demo-Branch: mapwhen" nunca llega al controlador.
        app.MapWhen(
            context => context.Request.Path.StartsWithSegments("/api/branching")
                && context.Request.Headers["X-Demo-Branch"] == "mapwhen",
            branch => branch.Run(context =>
                context.Response.WriteAsJsonAsync(
                    new { message = "Answered by the MapWhen branch. The controller did not run." },
                    context.RequestAborted)));

        // ---- UseWhen: middleware condicional que VUELVE al pipeline principal. ---------------------------
        // GET /api/branching?useWhen=true recibe una cabecera adicional y aun así llega al controlador.
        app.UseWhen(
            context => context.Request.Path.StartsWithSegments("/api/branching")
                && context.Request.Query["useWhen"] == "true",
            branch => branch.Use((context, next) =>
            {
                context.Response.Headers["X-Demo-UseWhen"] = "applied";
                return next(context);
            }));

        return app;
    }

    // Map mueve el prefijo coincidente de Path a PathBase. Los enlaces generados dentro de la rama siguen siendo correctos.
    private static Task WritePathsAsync(HttpContext context) =>
        context.Response.WriteAsync(
            $"PathBase: {context.Request.PathBase}\nPath: {context.Request.Path}\n");
}
