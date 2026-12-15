# Examples

**English** | [Español](README.es.md)

[`requests.http`](requests.http) contains a request for every demonstration in this repository.

1. Start the API from the `src` folder: `dotnet run --project MiddlewarePipeline.Api`
2. Open `requests.http` in Visual Studio, Rider or VS Code (with the [REST Client](https://marketplace.visualstudio.com/items?itemName=humao.rest-client) extension).
3. Click "Send request" above any request, with the console of the API visible.

## Experiments

Change the code and predict the result before you run it.

| Change | Question |
|---|---|
| Swap A and C in [`PipelineDemoExtensions.cs`](../src/MiddlewarePipeline.Api/Presentation/Extensions/PipelineDemoExtensions.cs) | In what order do they log now? |
| Move `UseRequestLogging()` after the exception handling block in [`Program.cs`](../src/MiddlewarePipeline.Api/Program.cs) | What does `GET /api/diagnostics/error` log now? Is the status code there? |
| Comment out `app.UseRateLimiter()` | Does anything tell you that the limit is gone? |
| Move `app.UseAuthorization()` before `app.UseRouting()` | What does `GET /api/secure/profile` return, and why? |
| Set `Maintenance:Enabled` to `true` while the API is running | Which URLs still work? |

After each change, run `dotnet test` in `src`. The tests that fail tell you what the order was protecting.
