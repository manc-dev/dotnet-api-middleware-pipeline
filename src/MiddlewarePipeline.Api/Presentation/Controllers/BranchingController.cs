using Microsoft.AspNetCore.Mvc;
using MiddlewarePipeline.Api.Presentation.Contracts;

namespace MiddlewarePipeline.Api.Presentation.Controllers;

/// <summary>El destino de las demos de MapWhen y UseWhen de PipelineDemoExtensions.</summary>
[ApiController]
[Route("api/branching")]
public sealed class BranchingController : ControllerBase
{
    [HttpGet]
    public ActionResult<MessageResponse> Get() => new MessageResponse("Answered by the controller.");
}
