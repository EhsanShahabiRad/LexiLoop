using LexiLoop.Application.Dictionary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryLookupServiceTests
{
    [Fact]
    public async Task Cached_lookup_does_not_call_provider()
    {
        await using var dbContext = CreateDbContext();
        var (english, german, unknown) = await SeedDictionaryBasicsAsync(dbContext);
        var word = new Word("house", english.Id);
        dbContext.Words.Add(word);
        dbContext.Meanings.Add(new Meaning(
            word,
            unknown.Id,
            "Haus",
            german.Id,
            sourceProvider: "manual"));
        await dbContext.SaveChangesAsync();
        var provider = new FakeTranslationProvider("SHOULD_NOT_BE_USED");
        var service = new EfDictionaryLookupService(dbContext, provider);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "de", "house"));

        Assert.True(result.IsCached);
        Assert.Equal(0, provider.CallCount);
        Assert.Equal("Haus", Assert.Single(result.Meanings).MeaningText);
    }

    [Fact]
    public async Task Uncached_lookup_creates_word_and_meaning()
    {
        await using var dbContext = CreateDbContext();
        await SeedDictionaryBasicsAsync(dbContext);
        var provider = new FakeTranslationProvider("Haus");
        var service = new EfDictionaryLookupService(dbContext, provider);

        var result = await service.LookupAsync(new DictionaryLookupRequest("en", "de", "house"));

        Assert.False(result.IsCached);
        Assert.Equal("house", result.NormalizedText);
        Assert.Equal("Haus", Assert.Single(result.Meanings).MeaningText);
        Assert.Equal(1, provider.CallCount);
        Assert.Equal(1, await dbContext.Words.CountAsync());
        Assert.Equal(1, await dbContext.Meanings.CountAsync());
        Assert.Empty(await dbContext.UserMeanings.ToListAsync());
    }

    [Fact]
    public async Task Normalized_reuse_avoids_provider_call_on_second_lookup()
    {
        await using var dbContext = CreateDbContext();
        await SeedDictionaryBasicsAsync(dbContext);
        var provider = new FakeTranslationProvider("Haus");
        var service = new EfDictionaryLookupService(dbContext, provider);

        await service.LookupAsync(new DictionaryLookupRequest("en", "de", "  House  "));
        var cached = await service.LookupAsync(new DictionaryLookupRequest("EN", "DE", "house"));

        Assert.True(cached.IsCached);
        Assert.Equal(1, provider.CallCount);
        Assert.Equal(1, await dbContext.Words.CountAsync());
        Assert.Equal(1, await dbContext.Meanings.CountAsync());
    }

    [Fact]
    public async Task Duplicate_dictionary_data_is_not_created()
    {
        await using var dbContext = CreateDbContext();
        await SeedDictionaryBasicsAsync(dbContext);
        var provider = new FakeTranslationProvider("Haus");
        var service = new EfDictionaryLookupService(dbContext, provider);

        await service.LookupAsync(new DictionaryLookupRequest("en", "de", "house"));
        await service.LookupAsync(new DictionaryLookupRequest("en", "de", "HOUSE"));
        await service.LookupAsync(new DictionaryLookupRequest("en", "de", " house "));

        Assert.Equal(1, provider.CallCount);
        Assert.Equal(1, await dbContext.Words.CountAsync());
        Assert.Equal(1, await dbContext.Meanings.CountAsync());
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new LexiLoopDbContext(options);
    }

    private static async Task<(Language English, Language German, PartOfSpeech Unknown)> SeedDictionaryBasicsAsync(
        LexiLoopDbContext dbContext)
    {
        var english = new Language("en", "English", "English", 1);
        var german = new Language("de", "German", "Deutsch", 2);
        var unknown = new PartOfSpeech("Unknown", "unknown", 99);

        dbContext.Languages.AddRange(english, german);
        dbContext.PartsOfSpeech.Add(unknown);
        await dbContext.SaveChangesAsync();

        return (english, german, unknown);
    }

    private sealed class FakeTranslationProvider(string translatedText) : ITranslationProvider
    {
        public int CallCount { get; private set; }

        public Task<TranslationResult> TranslateAsync(
            TranslationRequest request,
            CancellationToken cancellationToken = default)
        {
            CallCount++;

            return Task.FromResult(new TranslationResult(translatedText, "fake_provider"));
        }
    }
}
