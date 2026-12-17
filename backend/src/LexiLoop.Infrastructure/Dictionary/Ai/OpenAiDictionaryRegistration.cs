using LexiLoop.Application.Dictionary.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public static class OpenAiDictionaryRegistration
{
    public static IServiceCollection AddOpenAiDictionaryProvider(
        this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (!services.Any(item => item.ServiceType == typeof(OpenAiDictionaryModels)))
            services.AddSingleton(OpenAiDictionaryModels.FromConfiguration(configuration));
        services.TryAddSingleton<OpenAiDictionaryCallLimiter>();
        services.TryAddSingleton(_ => new OpenAiDictionaryTransport(
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                Timeout = Timeout.InfiniteTimeSpan
            },
            () => configuration["OPENAI_API_KEY"] ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY")));
        services.TryAddScoped(provider => new OpenAiDictionaryProvider(
            provider.GetRequiredService<OpenAiDictionaryTransport>(),
            provider.GetRequiredService<OpenAiDictionaryCallLimiter>(),
            provider.GetServices<IDictionaryAiWorkAuthorizer>(),
            enabled: provider.GetService<DevelopmentDictionaryAi>() is not null,
            runBudget: provider.GetService<DevelopmentDictionaryAi>() is null
                ? provider.GetService<OpenAiDictionaryRunBudget>() : null,
            enforceCostLimits: provider.GetService<DevelopmentDictionaryAi>() is null,
            logger: provider.GetService<ILogger<OpenAiDictionaryProvider>>(),
            models: provider.GetRequiredService<OpenAiDictionaryModels>()));
        services.AddScoped<IDictionaryQueryDiscoveryProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiQueryResolutionProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiSenseInventoryProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiTranslationCompletionProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiGrammarProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiLexicalRelationsProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiPronunciationProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryCoreCoverageProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiIdentityProvider>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        services.AddScoped<IDictionaryAiProviderSession>(provider =>
            provider.GetRequiredService<OpenAiDictionaryProvider>());
        return services;
    }
}
