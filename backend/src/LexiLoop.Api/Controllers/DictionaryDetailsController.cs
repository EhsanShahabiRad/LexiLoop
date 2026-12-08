using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dictionary")]
public sealed class DictionaryDetailsController(
    IDictionaryDetailsService details, IDictionaryQueryOperations operations,
    ILogger<DictionaryDetailsController> logger) : ControllerBase
{
    [HttpPost("details")]
    public Task<ActionResult<DictionaryDetailsResult>> RequestDetails(
        [FromBody] DictionaryDetailsRequest request,CancellationToken token) =>
        ExecuteDetails(() => details.RequestDetailsAsync(request,token),token);

    [HttpGet("details/{requestId:guid}")]
    public Task<ActionResult<DictionaryDetailsResult>> Read(Guid requestId,CancellationToken token) =>
        ExecuteDetails(() => details.ReadDetailsAsync(requestId,token),token);

    private async Task<ActionResult<DictionaryDetailsResult>> ExecuteDetails(
        Func<Task<DictionaryDetailsResult>> action,CancellationToken token)
    {
        try
        {
            var result=await action();
            return StatusCode(result.Status switch{"ready" or "partial"=>200,"pending"=>202,"needs_review"=>200,
                "not_found"=>404,"invalid_input"=>400,_=>503},result);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(Exception){logger.LogWarning("Focused dictionary details are unavailable.");return StatusCode(503);}
    }

    [HttpPost("resolve/continue")]
    public async Task<ActionResult<DictionaryResolutionResultDto>> Continue(
        [FromBody] DictionaryCoreContinuationRequest request,CancellationToken token)
    {
        try
        {
            var result=await details.ContinueCoreAsync(request,token);
            var mapped=Map(result.Matches,result.Progress,result.ReasonCode);
            return result.Admission=="invalid_input"?BadRequest(mapped):result.OperationId is null?StatusCode(503,mapped):Ok(mapped);
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(Exception){logger.LogWarning("Dictionary continuation is unavailable.");return StatusCode(503);}
    }

    [HttpGet("core/{operationId:guid}")]
    public async Task<ActionResult<DictionaryResolutionResultDto>> ReadCore(Guid operationId,CancellationToken token)
    {
        try
        {
            var result=await operations.ReadAsync(operationId,null,token);
            return result.Status is "not_found" or "unavailable" or "snapshot_stale"
                ?StatusCode(503,Map(result.Matches,result.Progress,result.ReasonCode))
                :Ok(Map(result.Matches,result.Progress,result.ReasonCode));
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
        catch(Exception){logger.LogWarning("Dictionary core status is unavailable.");return StatusCode(503);}
    }

    private static DictionaryResolutionResultDto Map(IReadOnlyList<DictionaryResolutionMatchDto> matches,
        DictionaryQueryProgress? progress,string? reason) =>
        new DictionaryResolutionResultDto(progress?.NormalizedQueryText??"",progress?.QueryLanguage??"",progress?.LearningLanguage??"",
            progress?.ReferenceLanguage??"",matches.Count>0?"resolved":"unavailable",matches)
        {CorePage=DictionaryCorePageDto.From(progress)}.CompactCore();
}
