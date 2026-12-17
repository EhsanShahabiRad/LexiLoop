using LexiLoop.Infrastructure.Persistence;
using LexiLoop.Infrastructure.Dictionary.Ai;
using LexiLoop.Infrastructure.Services;
using LexiLoop.Application.Collections;
using LexiLoop.Application.Authentication;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Application.Languages;
using LexiLoop.Application.Learning;
using LexiLoop.Application.UserLanguagePairs;
using LexiLoop.Application.UserVocabulary;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LexiLoop.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddLocalDictionaryCorrectionReview(
        this IServiceCollection services, IConfiguration configuration, string contentRootPath)
    {
        var connectionString = DatabaseConnectionString.Resolve(configuration, contentRootPath);
        services.AddDbContext<LexiLoopDbContext>(options => options.UseNpgsql(connectionString));
        services.TryAddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.TryAddSingleton<IDictionaryCorrectionReviewer, DeniedDictionaryCorrectionReviewer>();
        services.AddScoped<IDictionaryCorrectionReviewStore>(provider => new EfDictionaryAiRuntimeStore(
            provider.GetRequiredService<DbContextOptions<LexiLoopDbContext>>(),
            provider.GetRequiredService<IDateTimeProvider>(),
            correctionReviewer: provider.GetRequiredService<IDictionaryCorrectionReviewer>()));
        services.AddScoped<DictionaryCorrectionReviewService>();
        return services;
    }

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
        services.TryAddSingleton(new DictionaryQueryRuntimePolicy());
        services.TryAddSingleton<DictionaryQueryDispatchGate>();
        services.AddScoped<EfDictionaryAiRuntimeStore>();
        services.TryAddSingleton<IDictionaryCorrectionReviewer, DeniedDictionaryCorrectionReviewer>();
        services.AddScoped<IDictionaryCorrectionReviewStore>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddScoped<DictionaryCorrectionReviewService>();
        services.AddScoped<IDictionaryAiRuntimeStore>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddScoped<IDictionaryAiWorkAuthorizer>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddSingleton(new DictionaryAiRuntimePolicy(ProtocolVersion: "v2"));
        services.AddSingleton(new DictionaryCoreCoveragePolicy(ProtocolVersion: "v2"));
        services.AddScoped<IDictionaryCoreCoverageStore>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddScoped<DictionaryCoreCoverageService>();
        services.AddScoped<IDictionaryCoreCoverageScheduler>(provider => provider.GetRequiredService<DictionaryCoreCoverageService>());
        services.AddScoped<IDictionaryCoreCoverageProcessor>(provider => provider.GetRequiredService<DictionaryCoreCoverageService>());
        services.AddScoped<IDictionaryAiIdentityRuntimeStore>(provider => provider.GetRequiredService<EfDictionaryAiRuntimeStore>());
        services.AddScoped<DictionaryAiIdentityCoordinator>();
        services.AddScoped<DictionaryAiCoordinator>();
        services.AddScoped<IDictionaryAiResolutionFallback>(provider => provider.GetRequiredService<DictionaryAiCoordinator>());
        services.AddScoped<IDictionaryAiEnrichmentService>(provider => provider.GetRequiredService<DictionaryAiCoordinator>());
        services.AddScoped<IDictionaryQueryOperations>(provider => provider.GetRequiredService<DictionaryAiCoordinator>());
        services.AddScoped<IDictionaryDetailsService>(provider => provider.GetRequiredService<DictionaryAiCoordinator>());
        services.AddScoped<IDictionaryQueryProcessor>(provider => provider.GetRequiredService<DictionaryAiCoordinator>());
        services.AddScoped<CurrentUserContext>();
        services.AddScoped<ICurrentUserService>(provider => provider.GetRequiredService<CurrentUserContext>());
        services.AddScoped<IUserSessionService, EfUserSessionService>();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<ILanguageQueryService, EfLanguageQueryService>();
        services.AddScoped<IUserLanguagePairService, EfUserLanguagePairService>();
        services.AddScoped<EfDictionaryLookupService>();
        services.AddScoped<IDictionaryLookupService>(provider => provider.GetRequiredService<EfDictionaryLookupService>());
        services.AddScoped<IDictionaryResolutionStore>(provider => provider.GetRequiredService<EfDictionaryLookupService>());
        services.AddSingleton(new DictionaryResolutionPolicy(256, "de-verb-v1"));
        services.AddScoped<IDictionaryResolutionService, DictionaryResolutionService>();
        services.AddScoped<IUserVocabularyService, EfUserVocabularyService>();
        services.AddScoped<ILeitnerReviewService, EfLeitnerReviewService>();
        services.AddScoped<ICollectionService, EfCollectionService>();

        return services;
    }
}
