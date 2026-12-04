using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.UserLanguagePairs;
using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class ApplicationUseCaseTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Language_listing_returns_active_languages_in_sort_order()
    {
        await using var dbContext = CreateDbContext();
        var (english, german, persian) = await SeedLanguagesAsync(dbContext);
        var service = new EfLanguageQueryService(dbContext);

        var languages = await service.GetLanguagesAsync();

        Assert.Collection(
            languages,
            language => Assert.Equal(english.Id, language.Id),
            language => Assert.Equal(german.Id, language.Id),
            language => Assert.Equal(persian.Id, language.Id));
    }

    [Fact]
    public async Task User_language_pair_listing_returns_current_users_pairs()
    {
        await using var dbContext = CreateDbContext();
        var (english, german, persian) = await SeedLanguagesAsync(dbContext);
        var service = CreateUserLanguagePairService(dbContext);

        await service.CreateLanguagePairAsync(new CreateUserLanguagePairRequest(english.Id, german.Id));
        await service.CreateLanguagePairAsync(new CreateUserLanguagePairRequest(german.Id, persian.Id));

        var languagePairs = await service.GetLanguagePairsAsync();

        Assert.Equal(2, languagePairs.Count);
        Assert.Contains(languagePairs, pair => pair.SourceLanguage.Id == english.Id && pair.TargetLanguage.Id == german.Id);
        Assert.Contains(languagePairs, pair => pair.SourceLanguage.Id == german.Id && pair.TargetLanguage.Id == persian.Id);
    }

    [Fact]
    public async Task Creating_duplicate_language_pair_is_rejected()
    {
        await using var dbContext = CreateDbContext();
        var (english, german, _) = await SeedLanguagesAsync(dbContext);
        var service = CreateUserLanguagePairService(dbContext);

        await service.CreateLanguagePairAsync(new CreateUserLanguagePairRequest(english.Id, german.Id));

        await Assert.ThrowsAsync<ConflictException>(
            () => service.CreateLanguagePairAsync(new CreateUserLanguagePairRequest(english.Id, german.Id)));
    }

    [Fact]
    public async Task Creating_language_pair_creates_default_leitner_collection()
    {
        await using var dbContext = CreateDbContext();
        var (english, german, _) = await SeedLanguagesAsync(dbContext);
        var service = CreateUserLanguagePairService(dbContext);

        var languagePair = await service.CreateLanguagePairAsync(new CreateUserLanguagePairRequest(english.Id, german.Id));

        var collection = await dbContext.Collections.SingleAsync();
        Assert.Equal(languagePair.Id, collection.LanguagePairId);
        Assert.Equal("Leitner", collection.Name);
        Assert.Equal(CollectionKind.Leitner, collection.Kind);
        Assert.True(collection.IsSystem);
    }

    [Fact]
    public async Task Creating_language_pair_with_same_source_and_target_is_rejected()
    {
        await using var dbContext = CreateDbContext();
        var (english, _, _) = await SeedLanguagesAsync(dbContext);
        var service = CreateUserLanguagePairService(dbContext);

        await Assert.ThrowsAsync<ApplicationValidationException>(
            () => service.CreateLanguagePairAsync(new CreateUserLanguagePairRequest(english.Id, english.Id)));
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var dbContext = new LexiLoopDbContext(options);
        var user = new User("test-authenticated-user", "user@example.test");
        dbContext.Users.Add(user);
        dbContext.Entry(user).Property(entity => entity.Id).CurrentValue = UserId;
        dbContext.SaveChanges();
        return dbContext;
    }

    private static EfUserLanguagePairService CreateUserLanguagePairService(LexiLoopDbContext dbContext)
    {
        return new EfUserLanguagePairService(dbContext, new TestCurrentUserService(UserId));
    }

    private static async Task<(Language English, Language German, Language Persian)> SeedLanguagesAsync(
        LexiLoopDbContext dbContext)
    {
        var english = new Language("en", "English", "English", 1);
        var german = new Language("de", "German", "Deutsch", 2);
        var persian = new Language("fa", "Persian", "فارسی", 3);

        dbContext.Languages.AddRange(english, german, persian);
        await dbContext.SaveChangesAsync();

        return (english, german, persian);
    }

    private sealed class TestCurrentUserService(Guid userId) : ICurrentUserService
    {
        public Guid UserId { get; } = userId;
    }
}
