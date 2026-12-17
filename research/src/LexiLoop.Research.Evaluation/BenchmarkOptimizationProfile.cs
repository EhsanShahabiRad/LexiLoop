namespace LexiLoop.Research.Evaluation;

public sealed record BenchmarkOptimizationProfile(string Condition, bool StandardOutput,
    BenchmarkModelProfile Verification, bool PromptCaching)
{
    public void Validate(BenchmarkPlan plan, BenchmarkModelProfile mapping, BenchmarkModelProfile content)
    {
        Verification.Validate();
        if (Condition.Length is < 1 or > 64 || Condition.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-'))
            || plan.Arms.Count != 1 || plan.Arms[0] != "hybrid") throw new BenchmarkException("invalid_optimization_profile");
        if (!PromptCaching) return;
        foreach (var profile in new[] { mapping, content, Verification })
            if (!profile.SendPromptCacheOptions || profile.CachedInputUsdPerMillion is null or <= 0
                || profile.CacheWrite30mUsdPerMillion is null or <= 0
                || profile.CachedInputUsdPerMillion > profile.InputUsdPerMillion
                || profile.CacheWrite30mUsdPerMillion > profile.InputUsdPerMillion * 2.5m)
                throw new BenchmarkException("missing_cache_price");
    }
}
