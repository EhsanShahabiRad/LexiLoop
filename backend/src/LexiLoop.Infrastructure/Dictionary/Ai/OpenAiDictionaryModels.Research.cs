using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class OpenAiDictionaryModels
{
    public static OpenAiDictionaryModels ForResearch(IConfiguration configuration,
        bool standardOutput, bool promptCaching)
    {
        string? Read(string key) => configuration[key];
        var mapping = ReadProfile("OPENAI_DICTIONARY_MAPPING", Read(MappingKey), OpenAiDictionaryPolicy.Model, Read);
        var content = ReadProfile("OPENAI_DICTIONARY_CONTENT", Read(ContentKey), OpenAiDictionaryPolicy.ContentModel, Read);
        var verificationModel = Read("OPENAI_DICTIONARY_VERIFICATION_MODEL");
        if (string.IsNullOrWhiteSpace(verificationModel)) throw Invalid("OPENAI_DICTIONARY_VERIFICATION_MODEL");
        var verification = ReadProfile("OPENAI_DICTIONARY_VERIFICATION", verificationModel,
            OpenAiDictionaryPolicy.ContentModel, Read);
        return new(Cache(mapping, "MAPPING"), Cache(content, "CONTENT"))
        {
            VerificationProfile = Cache(verification, "VERIFICATION"),
            ResearchExecution = true, StandardOutput = standardOutput, PromptCaching = promptCaching
        };

        OpenAiDictionaryModelProfile Cache(OpenAiDictionaryModelProfile profile, string role)
        {
            if (!promptCaching) return profile;
            if (!profile.SendPromptCacheOptions) throw Invalid("RESEARCH_PROMPT_CACHE_OPTIONS");
            var prefix = "OPENAI_DICTIONARY_" + role;
            var read = Price(prefix + "_CACHED_INPUT_USD_PER_MILLION_TOKENS");
            var write = Price(prefix + "_CACHE_WRITE_30M_USD_PER_MILLION_TOKENS");
            if (read > profile.InputUsdPerToken || write > profile.InputUsdPerToken * 2.5m)
                throw Invalid(prefix + "_CACHE_PRICES");
            return profile with { CachedInputUsdPerToken = read, CacheWrite30mUsdPerToken = write };
        }
        decimal Price(string key)
        {
            if (!decimal.TryParse(Read(key), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
                || value <= 0 || value > 10000) throw Invalid(key);
            return value / 1000000m;
        }
    }

    internal string BindResearchContext(string text)
    {
        if (!ResearchExecution) return text;
        var context = JsonNode.Parse(text)!.AsObject();
        context["researchExecution"] = JsonSerializer.SerializeToNode(new
        {
            version = "dictionary-optimization-execution-v1", standardOutput = StandardOutput,
            promptCaching = PromptCaching, mapping = MappingProfile, generation = ContentProfile,
            verification = VerificationProfile
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return context.ToJsonString();
    }
}
