using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Services;
using LexiLoop.Infrastructure.Translation;
using LexiLoop.Application.Collections;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Languages;
using LexiLoop.Application.UserLanguagePairs;
using LexiLoop.Application.UserVocabulary;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LexiLoop.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string contentRootPath)
    {
        var connectionString = DatabaseConnectionString.Resolve(configuration, contentRootPath);

        services.AddDbContext<LexiLoopDbContext>(options =>
        {
            options.UseNpgsql(
                connectionString,
                npgsqlOptions => npgsqlOptions.MigrationsAssembly(typeof(LexiLoopDbContext).Assembly.FullName));
        });

        services.AddSingleton<ICurrentUserService, FakeCurrentUserService>();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<ILanguageQueryService, EfLanguageQueryService>();
        services.AddScoped<IUserLanguagePairService, EfUserLanguagePairService>();
        services.AddSingleton<ITranslationProvider>(serviceProvider =>
            new GoogleTranslateProvider(new HttpClient(), serviceProvider.GetRequiredService<IConfiguration>()));
        services.AddScoped<IDictionaryLookupService, EfDictionaryLookupService>();
        services.AddScoped<IUserVocabularyService, EfUserVocabularyService>();
        services.AddScoped<ICollectionService, EfCollectionService>();

        return services;
    }
}
