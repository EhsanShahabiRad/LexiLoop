using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Learning;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Route("api/user/review")]
public sealed class LeitnerReviewController(ILeitnerReviewService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<LeitnerDeckDto>> Get([FromQuery] Guid languagePairId, CancellationToken cancellationToken)
    {
        try { return Ok(await service.GetDeckAsync(languagePairId, cancellationToken)); }
        catch (ApplicationValidationException exception) { return BadRequest(new { error = exception.Message }); }
    }

    [HttpPost("{userMeaningId:guid}")]
    public async Task<ActionResult<LeitnerReviewResultDto>> Submit(Guid userMeaningId,
        SubmitLeitnerReviewRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await service.SubmitAsync(userMeaningId, request, cancellationToken)); }
        catch (ApplicationValidationException exception) { return BadRequest(new { error = exception.Message }); }
        catch (ConflictException exception) { return Conflict(new { error = exception.Message }); }
    }
}
