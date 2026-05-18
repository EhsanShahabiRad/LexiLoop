using LexiLoop.Application.Languages;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfLanguageQueryService(LexiLoopDbContext dbContext) : ILanguageQueryService
{
    public async Task<IReadOnlyList<LanguageDto>> GetLanguagesAsync(CancellationToken cancellationToken = default)
    {
        return await dbContext.Languages
            .AsNoTracking()
            .Where(language => language.IsActive)
            .OrderBy(language => language.SortOrder)
            .ThenBy(language => language.Name)
            .Select(language => new LanguageDto(
                language.Id,
                language.Code,
                language.Name,
                language.NativeName,
                language.SortOrder))
            .ToListAsync(cancellationToken);
    }
}
