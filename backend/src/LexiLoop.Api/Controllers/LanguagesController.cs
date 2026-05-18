using LexiLoop.Application.Languages;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Route("api/languages")]
public sealed class LanguagesController(ILanguageQueryService languageQueryService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<LanguageDto>>> GetLanguages(CancellationToken cancellationToken)
    {
        var languages = await languageQueryService.GetLanguagesAsync(cancellationToken);

        return Ok(languages);
    }
}
