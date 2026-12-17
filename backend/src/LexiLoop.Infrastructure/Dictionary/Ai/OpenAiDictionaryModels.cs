using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryModels
{
    public const string MappingKey = "OPENAI_DICTIONARY_MAPPING_MODEL";
    public const string ContentKey = "OPENAI_DICTIONARY_CONTENT_MODEL";
    public static OpenAiDictionaryModels Default { get; } = new();

    public string MappingModel => MappingProfile.Model;
    public string ContentModel => ContentProfile.Model;
    internal OpenAiDictionaryModelProfile MappingProfile { get; }
    internal OpenAiDictionaryModelProfile ContentProfile { get; }
    internal OpenAiDictionaryModelProfile VerificationProfile { get; private init; } = null!;
    internal bool ResearchExecution { get; private init; }
    internal bool StandardOutput { get; private init; }
    internal bool PromptCaching { get; private init; }

    public OpenAiDictionaryModels(string? mappingModel = null, string? contentModel = null)
        : this(ReadProfile("OPENAI_DICTIONARY_MAPPING", mappingModel, OpenAiDictionaryPolicy.Model, _ => null),
            ReadProfile("OPENAI_DICTIONARY_CONTENT", contentModel, OpenAiDictionaryPolicy.ContentModel, _ => null)) { }

    private OpenAiDictionaryModels(OpenAiDictionaryModelProfile mapping, OpenAiDictionaryModelProfile content)
    {
        MappingProfile = mapping;
        ContentProfile = content;
        VerificationProfile = content;
    }

    public static OpenAiDictionaryModels FromConfiguration(IConfiguration configuration,
        Func<string, string?>? readEnvironment = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        readEnvironment ??= Environment.GetEnvironmentVariable;
        string? Read(string key) => configuration[key] ?? readEnvironment(key);
        return new(ReadProfile("OPENAI_DICTIONARY_MAPPING", Read(MappingKey), OpenAiDictionaryPolicy.Model, Read),
            ReadProfile("OPENAI_DICTIONARY_CONTENT", Read(ContentKey), OpenAiDictionaryPolicy.ContentModel, Read));
    }

    private static OpenAiDictionaryModelProfile ReadProfile(string prefix, string? value, string fallback,
        Func<string, string?> read)
    {
        var model = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        ValidateModel(model, prefix + "_MODEL");
        var retained = model is OpenAiDictionaryPolicy.Model or OpenAiDictionaryPolicy.ContentModel
            ? OpenAiDictionaryPolicy.Profile(model) : null;
        var reasoning = read(prefix + "_REASONING_EFFORT");
        reasoning = string.IsNullOrWhiteSpace(reasoning) ? retained?.ReasoningEffort : reasoning.Trim();
        if (reasoning is null) throw Invalid(prefix + "_REASONING_EFFORT");
        if (reasoning is not ("omit" or "none" or "minimal" or "low" or "medium" or "high" or "xhigh" or "max"))
            throw Invalid(prefix + "_REASONING_EFFORT");
        var input = Price("_INPUT_USD_PER_MILLION_TOKENS", retained?.InputUsdPerToken);
        var output = Price("_OUTPUT_USD_PER_MILLION_TOKENS", retained?.OutputUsdPerToken);
        var timeout = Integer("_TIMEOUT_SECONDS", 1, 180);
        var maximum = Integer("_MAX_OUTPUT_TOKENS", 1, 16384);
        if (retained is null) { timeout ??= 75; maximum ??= 4096; }
        var response = read(prefix + "_RESPONSE_MODEL");
        response = string.IsNullOrWhiteSpace(response) ? null : response.Trim();
        if (response is not null) ValidateModel(response, prefix + "_RESPONSE_MODEL");
        var cache = read(prefix + "_SEND_PROMPT_CACHE_OPTIONS");
        var sendCache = retained is not null;
        if (!string.IsNullOrWhiteSpace(cache) && !bool.TryParse(cache, out sendCache))
            throw Invalid(prefix + "_SEND_PROMPT_CACHE_OPTIONS");
        return new(model, reasoning == "omit" ? null : reasoning, input, output, timeout, maximum, response, sendCache);

        decimal Price(string suffix, decimal? defaultPrice)
        {
            var text = read(prefix + suffix);
            if (string.IsNullOrWhiteSpace(text)) return defaultPrice ?? throw Invalid(prefix + suffix);
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price)
                || price <= 0 || price > 10000) throw Invalid(prefix + suffix);
            var perToken = price / 1000000m;
            if (perToken <= 0) throw Invalid(prefix + suffix);
            return perToken;
        }
        int? Integer(string suffix, int minimum, int maximumValue)
        {
            var text = read(prefix + suffix);
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number < minimum || number > maximumValue) throw Invalid(prefix + suffix);
            return number;
        }
    }

    private static void ValidateModel(string model, string key)
    {
        if (model.Length is < 1 or > 128 || model.Any(character => character < '!' || character > '~'))
            throw Invalid(key);
    }

    private static InvalidOperationException Invalid(string key) =>
        new($"Invalid or missing {key}. Check the dictionary model profile settings.");
}
