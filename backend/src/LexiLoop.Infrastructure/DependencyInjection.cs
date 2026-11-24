using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Services;
using LexiLoop.Application.Collections;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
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

        services.AddOpenAiDictionaryProvider(configuration);
        services.AddScoped<EfDictionaryAiRuntimeStore>();
        services.AddScoped<IDictionaryAiRuntimeStore>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddScoped<IDictionaryAiWorkAuthorizer>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddSingleton(new DictionaryAiRuntimePolicy());
        services.AddSingleton(new DictionaryCoreCoveragePolicy());
        services.AddScoped<IDictionaryCoreCoverageStore>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddScoped<DictionaryCoreCoverageService>();
        services.AddScoped<IDictionaryCoreCoverageScheduler>(provider => provider.GetRequiredService<DictionaryCoreCoverageService>());
        services.AddScoped<IDictionaryCoreCoverageProcessor>(provider => provider.GetRequiredService<DictionaryCoreCoverageService>());
        services.AddScoped<DictionaryAiCoordinator>();
        services.AddScoped<IDictionaryAiResolutionFallback>(provider => provider.GetRequiredService<DictionaryAiCoordinator>());
        services.AddScoped<IDictionaryAiEnrichmentService>(provider => provider.GetRequiredService<DictionaryAiCoordinator>());
        services.AddSingleton<ICurrentUserService, FakeCurrentUserService>();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<ILanguageQueryService, EfLanguageQueryService>();
        services.AddScoped<IUserLanguagePairService, EfUserLanguagePairService>();
        services.AddScoped<EfDictionaryLookupService>();
        services.AddScoped<IDictionaryLookupService>(provider => provider.GetRequiredService<EfDictionaryLookupService>());
        services.AddScoped<IDictionaryResolutionStore>(provider => provider.GetRequiredService<EfDictionaryLookupService>());
        services.AddSingleton(new DictionaryResolutionPolicy(256, "de-verb-v1"));
        services.AddScoped<IDictionaryResolutionService, DictionaryResolutionService>();
        services.AddScoped<IUserVocabularyService, EfUserVocabularyService>();
        services.AddScoped<ICollectionService, EfCollectionService>();

        return services;
    }
}
