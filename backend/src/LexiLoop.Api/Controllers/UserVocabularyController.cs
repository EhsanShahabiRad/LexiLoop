using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.UserVocabulary;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Route("api/user/vocabulary")]
public sealed class UserVocabularyController(IUserVocabularyService userVocabularyService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<UserMeaningDto>>> GetVocabulary(
        [FromQuery] Guid languagePairId,
        CancellationToken cancellationToken)
    {
        try
        {
            var vocabulary = await userVocabularyService.GetSavedMeaningsAsync(languagePairId, cancellationToken);

            return Ok(vocabulary);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPost]
    public async Task<ActionResult<UserMeaningDto>> SaveMeaning(
        SaveUserMeaningRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var userMeaning = await userVocabularyService.SaveMeaningAsync(request, cancellationToken);

            return Ok(userMeaning);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpDelete("{userMeaningId:guid}")]
    public async Task<IActionResult> RemoveMeaning(
        Guid userMeaningId,
        CancellationToken cancellationToken)
    {
        try
        {
            await userVocabularyService.RemoveMeaningAsync(userMeaningId, cancellationToken);

            return NoContent();
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }
}
