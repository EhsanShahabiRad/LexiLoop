using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public static class OpenAiDictionaryPolicy
{
    public const string Model = "gpt-6-luna";
    public const string ContentModel = "gpt-6.2-sol";
    public const string ModelRoutingVersion = "openai-verb-model-routing-v1";
    public const string PromptVersion = "lexiloop-openai-dictionary-prompt-v1";
    public const string TranslationDefinitionPromptVersion = "lexiloop-openai-translation-definition-prompt-v2";
    public const string MissingTranslationDefinitionPromptVersion = "lexiloop-openai-missing-translation-definition-prompt-v1";
    public const string ReferenceDefinitionPromptVersion = "lexiloop-openai-reference-definition-prompt-v2";
    public const string CorePromptVersion = "lexiloop-openai-verb-core-prompt-v3";
    public const string CompactCorePromptVersion = "lexiloop-openai-compact-verb-core-prompt-v2";
    public const string CompactQualityPromptVersion = "lexiloop-openai-compact-translation-quality-prompt-v3";
    public const string FocusedTimingVersion = "focused-verb-timing-v2";
    public const string GrammarPromptVersion = "lexiloop-openai-focused-grammar-prompt-v2";
    public const string ResolutionPromptVersion = "lexiloop-openai-verb-resolution-prompt-v4";
    public const string FocusedPromptVersion = "lexiloop-openai-lazy-verb-prompt-v2";
    public const string LimitsVersion = "lexiloop-ai-pilot-v1";
    public const string ProfileVersion = "de-verb-v1";
    public const int MaxInputTokens = 16_384;
    public const int MaxChainInputTokens = 49_152;
    public const int MaxChainOutputTokens = 65_536;
    public const int MaxRequestBytes = 262_144;
    public const int MaxResponseBytes = 1_048_576;
    public const decimal InputUsdPerToken = 0.10m / 1_000_000m;
    public const decimal OutputUsdPerToken = 0.50m / 1_000_000m;
    public const decimal MaxChainUsd = 0.05m;
    public const decimal MaxJobUsd = 0.10m;

    internal static OpenAiDictionaryModelProfile ModelFor(string schema, bool verification = false,
        OpenAiDictionaryModels? models = null) =>
        schema == DictionaryLazyContract.ResolutionSchema
            ? verification ? (models ?? OpenAiDictionaryModels.Default).VerificationProfile
                : (models ?? OpenAiDictionaryModels.Default).MappingProfile
        : schema is DictionaryLazyContract.CoreV3Schema or DictionaryLazyContract.DetailsV3Schema
            or DictionaryLazyContract.GrammarSchema or DictionaryAiPronunciationContract.SchemaVersion
            ? verification ? (models ?? OpenAiDictionaryModels.Default).VerificationProfile
                : (models ?? OpenAiDictionaryModels.Default).ContentProfile : Profile(Model);

    internal static OpenAiDictionaryModelProfile Profile(string model) => model switch
    {
        Model => new(Model, "none", InputUsdPerToken, OutputUsdPerToken),
        ContentModel => new(ContentModel, "medium", 2m / 1_000_000m, 10m / 1_000_000m),
        _ => throw Reject("model_mismatch")
    };

    internal static readonly string[] Languages = ["de", "en"];
    internal static readonly string[] PartsOfSpeech =
        ["adjective", "adverb", "interjection", "numeral", "pronoun", "noun", "verb",
            "adposition", "function_word", "phrase"];
    internal const string IpaLetters = "abcdefghijklmnopqrstuvwxyzæçðøħŋœɑɐɒɔəɛɜɡɣɦɪɫɲɹɾʀʁʃʊʋʌʎʒʔʕ";

    public static DictionaryAiComponentLimits ComponentLimits() =>
        new(4096, 64, 256, 32, 128, 8, 8, 16, 262_144);

    internal static bool IsCurrentVerb(string? schema) => schema is DictionaryLazyContract.ResolutionSchema
        or DictionaryLazyContract.CoreV3Schema or DictionaryLazyContract.DetailsV3Schema
        or DictionaryLazyContract.GrammarSchema or DictionaryAiPronunciationContract.SchemaVersion;

    public static (TimeSpan Timeout, int MaxOutputTokens) StageLimits(string stage, string? schemaVersion = null,
        bool verification = false, OpenAiDictionaryModels? models = null)
    {
        var profile = ModelFor(schemaVersion ?? "", verification, models);
        var fallback = LegacyStageLimits(stage, schemaVersion, profile);
        return IsCurrentVerb(schemaVersion)
            ? (TimeSpan.FromSeconds(profile.TimeoutSeconds ?? fallback.Timeout.TotalSeconds),
                profile.MaxOutputTokens ?? fallback.MaxOutputTokens) : fallback;
    }

    private static (TimeSpan Timeout, int MaxOutputTokens) LegacyStageLimits(string stage, string? schemaVersion,
        OpenAiDictionaryModelProfile profile) =>
        IsCurrentVerb(schemaVersion) && profile.Model == ContentModel
            ? (TimeSpan.FromSeconds(75), 4096) : DictionaryLazyContract.IsLazy(schemaVersion ?? "")
            ? (TimeSpan.FromSeconds(stage == "grammar_morphology" ? 45 : 20), 4096) : IsCoverage(schemaVersion)
            ? (TimeSpan.FromSeconds(45), 16_384) : stage switch
    {
        "query_resolution" => (TimeSpan.FromSeconds(10), 2048),
        "sense_inventory" => (TimeSpan.FromSeconds(20), 8192),
        "translation_completion" => (TimeSpan.FromSeconds(20), 8192),
        "grammar_morphology" => (TimeSpan.FromSeconds(45), 16_384),
        "lexical_relations" => (TimeSpan.FromSeconds(30), 8192),
        "pronunciation" => (TimeSpan.FromSeconds(20), 4096),
        _ => throw new DictionaryAiProviderException("unsupported_stage")
    };

    internal static bool IsCoverage(string? schema) => schema is
        DictionaryCoreCoverageContract.SchemaVersion or DictionaryAiIdentityContract.CoverageSchema
            or DictionaryCoreCoverageDiagnosticsContract.SchemaVersion;

    public static string Prompt(string schema, OpenAiDictionaryModels? models = null) =>
        models is { StandardOutput: true } && schema == DictionaryLazyContract.CoreV3Schema
            ? "lexiloop-openai-compact-verb-core-prompt-v1"
        : models is { StandardOutput: true } && schema == DictionaryAiCoreQualityContract.TranslationDefinitionSchema
            ? "lexiloop-openai-compact-translation-quality-prompt-v2"
        : schema==DictionaryLazyContract.DetailsV3Schema ? MissingTranslationDefinitionPromptVersion
        : schema == DictionaryLazyContract.CoreV3Schema ? CompactCorePromptVersion
        : DictionaryLazyContract.IsCorePage(schema) ? CorePromptVersion
        : schema==DictionaryAiCoreQualityContract.TranslationDefinitionSchema ? CompactQualityPromptVersion
        : DictionaryLazyContract.IsReferenceDefinition(schema)
        ? ReferenceDefinitionPromptVersion : schema == DictionaryAiCoreQualityContract.ReferenceSchemaVersion
        ? DictionaryAiCoreQualityContract.ReferencePromptVersion : schema == DictionaryLazyContract.ResolutionSchema
        ? ResolutionPromptVersion : schema == DictionaryLazyContract.GrammarSchema ? GrammarPromptVersion
        : DictionaryLazyContract.IsLazy(schema)
        ? FocusedPromptVersion : schema == DictionaryAiCoreQualityContract.SchemaVersion
        ? DictionaryAiCoreQualityContract.PromptVersion : schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion
        ? DictionaryCoreCoverageDiagnosticsContract.PromptVersion : schema == DictionaryQueryDiscoveryContract.SchemaVersion
        ? DictionaryQueryDiscoveryContract.PromptVersion : schema == DictionaryAiIdentityContract.CoverageSchema
        ? DictionaryAiIdentityContract.CoveragePrompt : DictionaryAiIdentityContract.IsIdentity(schema)
        ? DictionaryAiIdentityContract.PromptVersion : IsCoverage(schema)
        ? DictionaryCoreCoverageContract.PromptVersion : PromptVersion;

    public static string Limits(string schema) => schema is DictionaryAiCoreQualityContract.ReferenceSchemaVersion or DictionaryAiCoreQualityContract.TranslationDefinitionSchema
        ? DictionaryAiCoreQualityContract.ReferenceLimitsVersion : IsCurrentVerb(schema)
        ? "lexiloop-ai-verb-lazy-limits-v2" : DictionaryLazyContract.IsLazy(schema)
        ? "lexiloop-ai-verb-lazy-limits-v1" : schema == DictionaryAiCoreQualityContract.SchemaVersion
        ? DictionaryAiCoreQualityContract.LimitsVersion : schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion
        ? DictionaryCoreCoverageDiagnosticsContract.LimitsVersion : schema == DictionaryQueryDiscoveryContract.SchemaVersion
        ? DictionaryQueryDiscoveryContract.LimitsVersion : schema == DictionaryAiIdentityContract.CoverageSchema
        ? DictionaryAiIdentityContract.CoverageLimits : DictionaryAiIdentityContract.IsIdentity(schema)
        ? DictionaryAiIdentityContract.LimitsVersion : IsCoverage(schema)
        ? DictionaryCoreCoverageContract.LimitsVersion : LimitsVersion;

    internal static bool IsCore(string stage) =>
        stage is "query_resolution" or "sense_inventory" or "translation_completion";

    internal static DictionaryAiProviderException Reject(string code) => new(code);
}

internal sealed record OpenAiDictionaryModelProfile(string Model, string? ReasoningEffort,
    decimal InputUsdPerToken, decimal OutputUsdPerToken, int? TimeoutSeconds = null,
    int? MaxOutputTokens = null, string? ResponseModel = null, bool SendPromptCacheOptions = true)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CachedInputUsdPerToken { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CacheWrite30mUsdPerToken { get; init; }
    internal decimal Cost(int input, int output) => input * InputUsdPerToken + output * OutputUsdPerToken;
    internal decimal Cost(int input, int output, DictionaryAiCacheUsage cache)
    {
        cache.Validate(input);
        if (cache.IsEmpty) return Cost(input, output);
        if (CachedInputUsdPerToken is null or <= 0 || CacheWrite30mUsdPerToken is null or <= 0
            || CachedInputUsdPerToken > InputUsdPerToken || CacheWrite30mUsdPerToken > InputUsdPerToken * 2.5m)
            throw OpenAiDictionaryPolicy.Reject("usage_mismatch");
        var amount = (input - cache.CachedInputTokens - cache.CacheWrite30mTokens) * InputUsdPerToken
            + cache.CachedInputTokens * CachedInputUsdPerToken.Value
            + cache.CacheWrite30mTokens * CacheWrite30mUsdPerToken.Value + output * OutputUsdPerToken;
        return Math.Ceiling(amount * 100000000m) / 100000000m;
    }
    internal decimal MaximumCost(int input, int output) => CacheWrite30mUsdPerToken is null ? Cost(input, output)
        : Math.Ceiling((input * Math.Max(InputUsdPerToken, CacheWrite30mUsdPerToken.Value)
            + output * OutputUsdPerToken) * 100000000m) / 100000000m;
    internal decimal Reservation(int input, int output) => input * 2.5m * InputUsdPerToken + output * OutputUsdPerToken;
}
