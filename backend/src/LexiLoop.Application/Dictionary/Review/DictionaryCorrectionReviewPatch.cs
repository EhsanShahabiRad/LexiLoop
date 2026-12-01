using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Application.Dictionary.Review;

public sealed record DictionaryReviewPatchItem(string Kind, Guid TargetId, JsonElement After);

public sealed record ReviewSense(string DefinitionText, string DefinitionLanguage, string? UsageNote,
    string? RegisterLabel, string? DomainLabel);
public sealed record ReviewTranslation(string TranslationText, string TranslationLanguage, string? UsageNote, string? RegisterLabel);
public sealed record ReviewForm(string FormText, string? Tense, string? Mood, string? GrammaticalPerson,
    string? GrammaticalNumber, string? GrammaticalGender, string? GrammaticalCase, string? Degree, string? GrammarNote);
public sealed record ReviewGrammar(string? PrimaryAuxiliaryVerb, bool? IsIrregular, bool? IsReflexive, bool? IsSeparable,
    string? Transitivity, string? ConjugationClass, string? Notes, DictionaryAiGrammarProfile? Data);
public sealed record ReviewPronunciation(string Text, string Ipa, string? Accent, string? Region);
public sealed record ReviewRelation(string TargetText);

public static class DictionaryCorrectionReviewPatch
{
    public const string Version = "lexiloop-correction-review-v1";
    public const string Confirmation = """{"schemaVersion":"lexiloop-correction-review-v1","items":[]}""";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 64
    };
    private static readonly IReadOnlyDictionary<string, Type> Types = new Dictionary<string, Type>
    {
        ["sense"] = typeof(ReviewSense), ["translation"] = typeof(ReviewTranslation), ["form"] = typeof(ReviewForm),
        ["grammar"] = typeof(ReviewGrammar), ["pronunciation"] = typeof(ReviewPronunciation), ["relation"] = typeof(ReviewRelation)
    };

    public static IReadOnlyList<DictionaryReviewPatchItem> Parse(string input, bool allowConfirmation = false)
    {
        if (new UTF8Encoding(false, true).GetByteCount(input) > 65536) throw new ArgumentException("Patch exceeds 65536 bytes.");
        using var document = JsonDocument.Parse(input, new() { MaxDepth = 64 });
        Scan(document.RootElement);
        RequireFields(document.RootElement, ["schemaVersion", "items"]);
        if (document.RootElement.GetProperty("schemaVersion").GetString() != Version) throw new ArgumentException("Unsupported review contract.");
        var items = document.RootElement.GetProperty("items");
        if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > 64
            || items.GetArrayLength() == 0 && !allowConfirmation)
            throw new ArgumentException("A patch requires 1..64 items.");
        var result = new List<DictionaryReviewPatchItem>();
        var ids = new HashSet<Guid>();
        foreach (var item in items.EnumerateArray())
        {
            RequireFields(item, ["kind", "targetId", "after"]);
            var kind = item.GetProperty("kind").GetString() ?? "";
            var rawId = item.GetProperty("targetId").GetString();
            if (!Types.TryGetValue(kind, out var type) || !Guid.TryParseExact(rawId, "D", out var id)
                || id == Guid.Empty || !ids.Add(id)) throw new ArgumentException("Invalid or duplicate patch target.");
            var after = item.GetProperty("after");
            var fields = type.GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToArray();
            RequireFields(after, fields);
            _ = after.Deserialize(type, Json) ?? throw new ArgumentException("A typed after value is required.");
            result.Add(new(kind, id, after.Clone()));
        }
        return result;
    }

    public static T Read<T>(DictionaryReviewPatchItem item) =>
        item.After.Deserialize<T>(Json) ?? throw new ArgumentException("Invalid typed patch.");

    public static string RequiredText(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096) throw new ArgumentException("A bounded nonempty text is required.");
        var normalized = value.Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length > 4096) throw new ArgumentException("Normalized text exceeds 4096 characters.");
        return normalized;
    }

    public static string? OptionalText(string? value) => value is null ? null : RequiredText(value);

    private static void RequireFields(JsonElement value, string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object
            || !value.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(expected.Order()))
            throw new ArgumentException("Unknown or missing patch fields.");
    }

    private static void Scan(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in value.EnumerateObject())
            {
                if (!names.Add(p.Name)) throw new ArgumentException("Duplicate JSON fields.");
                Scan(p.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var child in value.EnumerateArray()) Scan(child);
        else if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!;
            if (text.Length > 4096 || text.Any(c => char.IsControl(c) && c is not '\n' and not '\r' and not '\t'))
                throw new ArgumentException("Invalid bounded text.");
            _ = new UTF8Encoding(false, true).GetBytes(text);
        }
    }
}
