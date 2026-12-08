using LexiLoop.Application.Dictionary;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace LexiLoop.Api.Controllers;

[ApiController]
[DictionaryResolutionValidation]
[Route("api/dictionary")]
public sealed class DictionaryResolutionController(
    IDictionaryResolutionService resolutionService,
    ILogger<DictionaryResolutionController> logger) : ControllerBase
{
    [HttpPost("resolve")]
    [ProducesResponseType<DictionaryResolutionResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<DictionaryResolutionResultDto>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<DictionaryResolutionResultDto>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<DictionaryResolutionResultDto>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<DictionaryResolutionResultDto>> Resolve(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DictionaryResolutionRequest? request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = (await resolutionService.ResolveAsync(request, cancellationToken)).CompactCore();
            return result.Status switch
            {
                "resolved" or "not_found" => Ok(result),
                "invalid_input" => BadRequest(result),
                "unavailable" => StatusCode(StatusCodes.Status503ServiceUnavailable, result),
                _ => StatusCode(StatusCodes.Status500InternalServerError,
                    DictionaryResolutionResultDto.Empty(request, "unavailable"))
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogError("Dictionary resolution failed.");
            return StatusCode(StatusCodes.Status500InternalServerError,
                DictionaryResolutionResultDto.Empty(request, "unavailable"));
        }
    }
}

public sealed class DictionaryResolutionValidationAttribute : Attribute,
    Microsoft.AspNetCore.Mvc.Filters.IActionFilter, Microsoft.AspNetCore.Mvc.Filters.IOrderedFilter
{
    public int Order => -3000;

    public void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
    {
        if (!context.ModelState.IsValid)
        {
            context.Result = new BadRequestObjectResult(DictionaryResolutionResultDto.Empty(null, "invalid_input"));
        }
    }

    public void OnActionExecuted(Microsoft.AspNetCore.Mvc.Filters.ActionExecutedContext context)
    {
    }
}
