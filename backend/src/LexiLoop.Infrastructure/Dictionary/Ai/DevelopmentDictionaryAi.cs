using LexiLoop.Application.Dictionary.Ai;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

// One logical runtime per database. PostgreSQL owns attempts and the exclusive dispatch lock.
public sealed class DevelopmentDictionaryAi : IDictionaryQueryAllocation
{
    public const string UnknownCostPolicyVersion = "development-unknown-cost-isolation-v1";
    internal static bool AllowsUnsettledHistory(IDictionaryQueryAllocation? allocation, DictionaryQueryRuntimePolicy? policy) =>
        allocation is DevelopmentDictionaryAi && policy is { Enabled: true, EnforceCostLimits: false };
    private int stopped;
    public Guid AllocationId => new("a013acc5-fec3-41cb-9f7b-65ac3acf503a");
    public bool IsActive => Volatile.Read(ref stopped) == 0;
    public bool IsOperator => false;
    public bool CanResumeAfterRestart => true;
    public void Stop() => Interlocked.Exchange(ref stopped, 1);
}

public static class DevelopmentDictionaryAiRegistration
{
    public static IServiceCollection AddDevelopmentDictionaryAi(this IServiceCollection services,
        string environment, string urls)
    {
        if (environment != "Development") return services;
        var addresses = urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (addresses.Length == 0 || addresses.Any(value => !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || !uri.IsLoopback || uri.Scheme is not ("http" or "https")))
            throw new InvalidOperationException("Development dictionary AI requires loopback bindings.");
        services.AddSingleton<DevelopmentDictionaryAi>();
        services.AddSingleton<IDictionaryQueryAllocation>(provider => provider.GetRequiredService<DevelopmentDictionaryAi>());
        services.Replace(ServiceDescriptor.Singleton(new DictionaryQueryRuntimePolicy(true, EnforceCostLimits: false)));
        return services;
    }
}
