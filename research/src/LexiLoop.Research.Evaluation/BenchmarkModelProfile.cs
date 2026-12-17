using System.Globalization;
using Microsoft.Extensions.Configuration;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Research.Evaluation;

public sealed record BenchmarkModelProfile(string Model, string? ReasoningEffort, decimal InputUsdPerMillion,
    decimal OutputUsdPerMillion, int TimeoutSeconds, int MaxOutputTokens, string? ResponseModel = null,
    bool SendPromptCacheOptions = false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CachedInputUsdPerMillion { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CacheWrite30mUsdPerMillion { get; init; }
    public decimal Cost(int input, int output) => input * InputUsdPerMillion / 1000000m + output * OutputUsdPerMillion / 1000000m;
    public decimal Reservation(int input) => input * 2.5m * InputUsdPerMillion / 1000000m + MaxOutputTokens * OutputUsdPerMillion / 1000000m;
    public void Validate()
    {
        static bool ModelId(string s) => s is { Length: > 0 and <= 128 } && s.All(c => c >= '!' && c <= '~');
        if (!ModelId(Model) || ResponseModel is not null && !ModelId(ResponseModel)
            || ReasoningEffort is not (null or "none" or "minimal" or "low" or "medium" or "high" or "xhigh" or "max")
            || InputUsdPerMillion is <= 0 or > 10000 || OutputUsdPerMillion is <= 0 or > 10000
            || InputUsdPerMillion / 1000000m <= 0 || OutputUsdPerMillion / 1000000m <= 0
            || TimeoutSeconds is < 1 or > 180 || MaxOutputTokens is < 1 or > 16384)
            throw new BenchmarkException("invalid_model_profile");
    }

    public void AddConfiguration(IDictionary<string, string?> values, string role)
    {
        var prefix = "OPENAI_DICTIONARY_" + role;
        values[prefix + "_MODEL"] = Model;
        values[prefix + "_CACHED_INPUT_USD_PER_MILLION_TOKENS"] = CachedInputUsdPerMillion?.ToString(CultureInfo.InvariantCulture);
        values[prefix + "_CACHE_WRITE_30M_USD_PER_MILLION_TOKENS"] = CacheWrite30mUsdPerMillion?.ToString(CultureInfo.InvariantCulture);
        values[prefix + "_REASONING_EFFORT"] = ReasoningEffort ?? "omit";
        values[prefix + "_INPUT_USD_PER_MILLION_TOKENS"] = InputUsdPerMillion.ToString(CultureInfo.InvariantCulture);
        values[prefix + "_OUTPUT_USD_PER_MILLION_TOKENS"] = OutputUsdPerMillion.ToString(CultureInfo.InvariantCulture);
        values[prefix + "_TIMEOUT_SECONDS"] = TimeoutSeconds.ToString(CultureInfo.InvariantCulture);
        values[prefix + "_MAX_OUTPUT_TOKENS"] = MaxOutputTokens.ToString(CultureInfo.InvariantCulture);
        values[prefix + "_RESPONSE_MODEL"] = ResponseModel ?? "";
        values[prefix + "_SEND_PROMPT_CACHE_OPTIONS"] = SendPromptCacheOptions.ToString();
    }

    public static BenchmarkModelProfile FromConfiguration(IConfiguration configuration, string role)
    {
        var prefix = "OPENAI_DICTIONARY_" + role;
        string? Read(string suffix) => configuration[prefix + suffix] ?? Environment.GetEnvironmentVariable(prefix + suffix);
        var model = Read("_MODEL");
        model = string.IsNullOrWhiteSpace(model) ? role == "MAPPING" ? OpenAiDictionaryPolicy.Model : OpenAiDictionaryPolicy.ContentModel : model.Trim();
        var luna = model == OpenAiDictionaryPolicy.Model; var sol = model == OpenAiDictionaryPolicy.ContentModel;
        decimal Price(string key, decimal? fallback)
        {
            var value = Read(key);
            if (string.IsNullOrWhiteSpace(value)) return fallback ?? throw new BenchmarkException("missing_model_price");
            return decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? number : throw new BenchmarkException("invalid_model_price");
        }
        int Number(string key, int fallback) => string.IsNullOrWhiteSpace(Read(key)) ? fallback
            : int.TryParse(Read(key), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new BenchmarkException("invalid_model_limit");
        var effort = Read("_REASONING_EFFORT");
        effort = string.IsNullOrWhiteSpace(effort) ? luna ? "none" : sol ? "medium" : throw new BenchmarkException("missing_reasoning_effort") : effort.Trim();
        var cache = Read("_SEND_PROMPT_CACHE_OPTIONS");
        var result = new BenchmarkModelProfile(model, effort == "omit" ? null : effort,
            Price("_INPUT_USD_PER_MILLION_TOKENS", luna ? 0.1m : sol ? 2m : null),
            Price("_OUTPUT_USD_PER_MILLION_TOKENS", luna ? 0.5m : sol ? 10m : null),
            Number("_TIMEOUT_SECONDS", sol ? 75 : luna ? 20 : 75), Number("_MAX_OUTPUT_TOKENS", 4096),
            string.IsNullOrWhiteSpace(Read("_RESPONSE_MODEL")) ? null : Read("_RESPONSE_MODEL")!.Trim(),
            string.IsNullOrWhiteSpace(cache) ? luna || sol : bool.TryParse(cache, out var b) ? b : throw new BenchmarkException("invalid_cache_setting"));
        result.Validate(); return result;
    }
}

public sealed record BenchmarkApproval(Guid Id, BenchmarkPlan Plan, BenchmarkModelProfile Mapping,
    BenchmarkModelProfile Content, BenchmarkModelProfile Direct, decimal MaximumUsd, DateTime ExpiresAtUtc,
    bool AllowPaidProvider, bool AllowDisposableDatabase)
{
    public BenchmarkDatabaseTarget Target { get; init; } = BenchmarkDatabaseTarget.Legacy;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public BenchmarkOptimizationProfile? Optimization { get; init; }
    public void Validate(DateTime utcNow)
    {
        Target.Validate();
        Optimization?.Validate(Plan, Mapping, Content);
        BenchmarkValidation.Plan(Plan); Mapping.Validate(); Content.Validate(); Direct.Validate();
        if (Id == Guid.Empty || !AllowPaidProvider || !AllowDisposableDatabase || MaximumUsd is <= 0 or > 10000
            || ExpiresAtUtc.Kind != DateTimeKind.Utc || ExpiresAtUtc <= utcNow || ExpiresAtUtc > utcNow.AddDays(1)
            || Plan.ReferenceStatus != "source_reviewed") throw new BenchmarkException("invalid_live_approval");
    }
}
