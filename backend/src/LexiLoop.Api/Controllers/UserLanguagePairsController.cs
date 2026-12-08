using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.UserLanguagePairs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Route("api/user/language-pairs")]
public sealed class UserLanguagePairsController(IUserLanguagePairService userLanguagePairService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UserLanguagePairDto>>> GetLanguagePairs(
        CancellationToken cancellationToken)
    {
        var languagePairs = await userLanguagePairService.GetLanguagePairsAsync(cancellationToken);

        return Ok(languagePairs);
    }

    [HttpPost]
    public async Task<ActionResult<UserLanguagePairDto>> CreateLanguagePair(
        CreateUserLanguagePairRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var languagePair = await userLanguagePairService.CreateLanguagePairAsync(request, cancellationToken);

            return CreatedAtAction(nameof(GetLanguagePairs), languagePair);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (ConflictException exception)
        {
            return Conflict(new { error = exception.Message });
        }
    }

    [Authorize]
    [HttpPut("{languagePairId:guid}/preferred")]
    public async Task<ActionResult<UserLanguagePairDto>> SetPreferredLanguagePair(
        Guid languagePairId,
        CancellationToken cancellationToken)
    {
        try
        {
            var pair = await userLanguagePairService.SetPreferredLanguagePairAsync(languagePairId, cancellationToken);
            return pair is null ? NotFound() : Ok(pair);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }
}
