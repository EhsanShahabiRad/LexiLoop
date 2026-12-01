using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Dictionary;

internal static class DictionarySenseMetadata
{
    private static readonly HashSet<string> Registers = new(StringComparer.Ordinal)
    {
        "archaic", "colloquial", "dated", "derogatory", "euphemistic", "formal", "humorous",
        "informal", "literary", "obsolete", "offensive", "poetic", "rare", "slang", "vulgar"
    };

    internal static Labels Read(WordSense sense)
    {
        var register = sense.RegisterLabel;
        var domain = sense.DomainLabel;
        if (register is not null && domain is not null || sense.FeaturesJson is not { Length: > 0 and <= 65536 })
            return new(register, domain);

        try
        {
            using var document = JsonDocument.Parse(sense.FeaturesJson, new JsonDocumentOptions { MaxDepth = 16 });
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                register ??= ReadList(document.RootElement, "tags", value => Registers.Contains(value));
                domain ??= ReadList(document.RootElement, "topics", value => value.All(character =>
                    char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '_'));
            }
        }
        catch (JsonException)
        {
            // Optional imported metadata must never prevent a canonical lookup.
        }
        return new(register, domain);
    }

    private static string? ReadList(JsonElement root, string name, Func<string, bool> supported)
    {
        var properties = root.EnumerateObject().Where(property => property.NameEquals(name)).ToArray();
        if (properties.Length != 1 || properties[0].Value.ValueKind != JsonValueKind.Array
            || properties[0].Value.GetArrayLength() > 32) return null;

        var values = properties[0].Value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!.Trim())
            .Where(value => value.Length is > 0 and <= 64 && supported(value))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(4).ToArray();
        return values.Length == 0 ? null : string.Join("; ", values);
    }

    internal sealed record Labels(string? RegisterLabel, string? DomainLabel);

    internal static DictionaryCoverageSenseQualifiers Qualifiers(WordSense sense)
    {
        var unknown = new DictionaryCoverageSenseQualifiers(null, null, [], []);
        if (sense.FeaturesJson is not { Length: > 0 and <= 65536 }) return unknown;
        try
        {
            using var document = JsonDocument.Parse(sense.FeaturesJson, new JsonDocumentOptions { MaxDepth = 16 });
            var grammar = Unique(document.RootElement, "grammar");
            return new(Flag(Unique(grammar, "reflexive")), Flag(Unique(grammar, "impersonal")),
                Tokens(Unique(grammar, "transitivity"), DictionaryCoreCoverageDiagnosticsContract.TransitivityValues),
                Tokens(Unique(document.RootElement, "tags"), DictionaryCoreCoverageDiagnosticsContract.UsageValues));
        }
        catch (JsonException) { return unknown; }
    }

    private static bool? Flag(JsonElement value) => value.ValueKind switch
    { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };

    private static JsonElement Unique(JsonElement value, string name)
    {
        if (value.ValueKind != JsonValueKind.Object) return default;
        var properties = value.EnumerateObject().Where(item => item.NameEquals(name)).ToArray();
        return properties.Length == 1 ? properties[0].Value : default;
    }

    private static string[] Tokens(JsonElement value, IReadOnlyList<string> supported) =>
        value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 32 ? []
            : value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!.Trim()).Where(supported.Contains)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
}
