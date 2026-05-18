using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Dictionary;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Route("api/dictionary")]
public sealed class DictionaryController(IDictionaryLookupService dictionaryLookupService) : ControllerBase
{
    [HttpGet("lookup")]
    public async Task<ActionResult<DictionaryLookupResultDto>> Lookup(
        [FromQuery] string sourceLanguage,
        [FromQuery] string targetLanguage,
        [FromQuery] string text,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await dictionaryLookupService.LookupAsync(
                new DictionaryLookupRequest(sourceLanguage, targetLanguage, text),
                cancellationToken);

            return Ok(result);
        }
        catch (ApplicationValidationException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
        catch (TranslationProviderException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = exception.Message });
        }
    }
}
