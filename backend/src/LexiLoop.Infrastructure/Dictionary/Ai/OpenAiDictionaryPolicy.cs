using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public static class OpenAiDictionaryPolicy
{
    public const string Model = "gpt-6-luna";
    public const string PromptVersion = "lexiloop-openai-dictionary-prompt-v1";
    public const string TranslationDefinitionPromptVersion = "lexiloop-openai-translation-definition-prompt-v2";
    public const string ReferenceDefinitionPromptVersion = "lexiloop-openai-reference-definition-prompt-v2";
    public const string CorePromptVersion = "lexiloop-openai-verb-core-prompt-v3";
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

    internal static readonly string[] Languages = ["de", "en"];
    internal static readonly string[] PartsOfSpeech =
        ["adjective", "adverb", "interjection", "numeral", "pronoun", "noun", "verb",
            "adposition", "function_word", "phrase"];
    internal const string IpaLetters = "abcdefghijklmnopqrstuvwxyzæçðøħŋœɑɐɒɔəɛɜɡɣɦɪɫɲɹɾʀʁʃʊʋʌʎʒʔʕ";

    internal static DictionaryAiComponentLimits ComponentLimits() =>
        new(4096, 64, 256, 32, 128, 8, 8, 16, 262_144);

    public static (TimeSpan Timeout, int MaxOutputTokens) StageLimits(string stage, string? schemaVersion = null) =>
        DictionaryLazyContract.IsLazy(schemaVersion ?? "")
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

    internal static string Prompt(string schema) => DictionaryLazyContract.IsTranslationDefinition(schema) ? TranslationDefinitionPromptVersion
        : DictionaryLazyContract.IsCorePage(schema) ? CorePromptVersion
        : schema==DictionaryAiCoreQualityContract.TranslationDefinitionSchema ? DictionaryAiCoreQualityContract.TranslationDefinitionPromptVersion
        : DictionaryLazyContract.IsReferenceDefinition(schema)
        ? ReferenceDefinitionPromptVersion : schema == DictionaryAiCoreQualityContract.ReferenceSchemaVersion
        ? DictionaryAiCoreQualityContract.ReferencePromptVersion : schema == DictionaryLazyContract.ResolutionSchema
        ? ResolutionPromptVersion : DictionaryLazyContract.IsLazy(schema)
        ? FocusedPromptVersion : schema == DictionaryAiCoreQualityContract.SchemaVersion
        ? DictionaryAiCoreQualityContract.PromptVersion : schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion
        ? DictionaryCoreCoverageDiagnosticsContract.PromptVersion : schema == DictionaryQueryDiscoveryContract.SchemaVersion
        ? DictionaryQueryDiscoveryContract.PromptVersion : schema == DictionaryAiIdentityContract.CoverageSchema
        ? DictionaryAiIdentityContract.CoveragePrompt : DictionaryAiIdentityContract.IsIdentity(schema)
        ? DictionaryAiIdentityContract.PromptVersion : IsCoverage(schema)
        ? DictionaryCoreCoverageContract.PromptVersion : PromptVersion;

    internal static string Limits(string schema) => schema is DictionaryAiCoreQualityContract.ReferenceSchemaVersion or DictionaryAiCoreQualityContract.TranslationDefinitionSchema
        ? DictionaryAiCoreQualityContract.ReferenceLimitsVersion : DictionaryLazyContract.IsLazy(schema)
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
