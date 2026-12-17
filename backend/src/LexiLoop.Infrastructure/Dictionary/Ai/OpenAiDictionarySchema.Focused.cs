using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

internal static partial class OpenAiDictionarySchema
{
    internal static JsonObject ForRequest<T>(string stage, string version, object request)
    {
        var schema = Create<T>(stage, version);
        JsonNode Resolve(JsonNode node)
        {
            if (node["$ref"] is { } reference) return Resolve(schema["$defs"]![reference.GetValue<string>().Split('/')[^1]]!);
            if (node["anyOf"] is JsonArray alternatives)
                return Resolve(alternatives.First(n => n?["type"]?.GetValue<string>() != "null")!);
            return node;
        }
        JsonNode Field(JsonNode node, string key) => Resolve(node)["properties"]![key]!;
        void Bounds(JsonNode array, int minimum, int maximum) { array["minItems"] = minimum; array["maxItems"] = maximum; }
        void Choices(JsonNode field, IEnumerable<string> values) => Resolve(field)["enum"] =
            new JsonArray(values.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
        void References(JsonNode array, IEnumerable<string> values)
        {
            var refs = values.ToArray(); Bounds(array, 0, refs.Length);
            if (refs.Length > 0) Choices(array["items"]!, refs);
        }
        if (request is DictionaryVerbOwnerResolutionRequest)
        {
            var candidate = Field(Field(schema, "data"), "candidates")["items"]!;
            var reference = Resolve(Field(candidate, "reference"));
            reference["pattern"] = DictionaryLazyContract.ResolutionReferencePattern;
            reference["minLength"] = 1;
            reference["maxLength"] = 64;
            var form = Resolve(Field(candidate, "matchedForm"));
            Choices(Field(form, "formType"), ["inflected"]);
            foreach (var field in new[] { "mood", "tense", "person", "number" })
                form["properties"]![field] = new JsonObject { ["type"] = "null" };
        }
        var ownerCore = request switch
        {
            DictionaryVerbCoreV2Request versioned => versioned.ToLegacy(),
            DictionaryVerbCoreRequest core => core,
            _ => null
        };
        if (ownerCore is { QueryLanguage: "de", ExistingData.Count: > 0 }
            && ownerCore.ExistingData.All(o => o.Lemma == ownerCore.QueryText))
        {
            var candidate = Resolve(Field(Field(schema, "data"), "candidates")["items"]!);
            Choices(Field(candidate, "lemma"), [ownerCore.QueryText]);
            Choices(Field(candidate, "matchType"), ["headword"]);
            candidate["properties"]!["matchedForm"] = new JsonObject { ["type"] = "null" };
            candidate["properties"]!["existingLexemeRef"] = new JsonObject { ["type"] = "string",
                ["enum"] = new JsonArray(ownerCore.ExistingData.Select(o => (JsonNode?)JsonValue.Create(o.Reference)).ToArray()) };
        }
        if (version == DictionaryLazyContract.GrammarSchema && request is DictionaryVerbGrammarSectionRequest grammar)
        {
            var data = Field(schema, "data"); var additions = Field(data, "additions"); var section = grammar.Selector.Section;
            foreach (var (field, selected, maximum) in new[]
            { ("classification", "classification", 5), ("principalParts", "principal_parts", 5), ("activeParadigms", "active_slot", 1), ("senseValency", "sense_valency", 1) })
                Bounds(Field(additions, field), 0, section == selected ? maximum : 0);
            Choices(Field(Field(additions, "classification")["items"]!, "key"),
                ["conjugation_class", "separability", "reflexivity", "auxiliary_selection", "verb_kind"]);
            Choices(Field(Field(additions, "principalParts")["items"]!, "key"),
                ["infinitive", "present_3sg", "preterite", "past_participle", "auxiliary"]);
            var compound = grammar.Selector.Tense is "perfect" or "pluperfect" or "future_i" or "future_ii" or "wuerde_present" or "wuerde_perfect";
            Bounds(Field(data, "atomicForms"), 0, section == "active_slot" && !compound ? 8 : 0);
            References(Field(data, "acceptedFormRefs"), grammar.ExistingData.Forms.Select(f => f.Reference));
            References(Field(data, "acceptedGrammarProfileRefs"), grammar.ExistingData.GrammarProfiles.Select(p => p.Reference));
            if (section == "sense_valency")
                Choices(Field(Resolve(Field(additions, "senseValency"))["items"]!, "senseRef"),
                    grammar.ExistingData.Lexeme.Senses.Select(s => s.Reference));
            if (section == "active_slot")
            {
                var slot = Field(additions, "activeParadigms")["items"]!;
                foreach (var (field, value) in new[] { ("mood", grammar.Selector.Mood), ("tense", grammar.Selector.Tense),
                    ("person", grammar.Selector.Person), ("number", grammar.Selector.Number) })
                {
                    if (value is not null) Choices(Field(slot, field), [value]);
                    else Resolve(slot)["properties"]![field] = new JsonObject { ["type"] = "null" };
                }
            }
        }
        if(request is DictionarySenseDetailsV3Request translated)
        {
            var definitions=Field(schema,"translationDefinitions");
            var targets=translated.RequestedTranslationDefinitions; Bounds(definitions,0,targets.Count);
            Choices(Field(definitions["items"]!,"senseRef"),[translated.ExistingData.Senses.Single().Reference]);
            if(targets.Count>0)
            {
                Choices(Field(definitions["items"]!,"translationRef"),targets.Select(t=>t.TranslationRef));
                Choices(Field(definitions["items"]!,"translationText"),targets.Select(t=>t.TranslationText));
            }
        }
        var details = request is DictionarySenseDetailsV2Request v2 ? v2.ToLegacy() : request as DictionarySenseDetailsRequest;
        if (DictionaryLazyContract.IsSenseDetails(version) && details is not null)
        {
            var sense = details.ExistingData.Senses.Single(); var data = Field(schema, "data");
            var notes = Field(data, "translationNotes"); Bounds(notes, sense.Translations.Count, sense.Translations.Count);
            if (sense.Translations.Count > 0) Choices(Field(notes["items"]!, "translationRef"), sense.Translations.Select(t => t.Reference));
            var relations = Field(data, "relations"); Bounds(relations, 2, 2);
            Choices(Field(relations["items"]!, "senseRef"), [sense.Reference]);
            References(Field(relations["items"]!, "acceptedRelationRefs"), details.Relations.Select(r => r.Reference));
            Bounds(Field(relations["items"]!, "additions"), 0, 8);
        }
        PruneUnusedDefinitions(schema);
        return schema;
    }

    private static void PruneUnusedDefinitions(JsonObject schema)
    {
        if (schema["$defs"] is not JsonObject definitions) return;
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        Visit(schema);
        foreach (var name in definitions.Select(pair => pair.Key).ToArray())
            if (!reachable.Contains(name)) definitions.Remove(name);
        if (definitions.Count == 0) schema.Remove("$defs");

        void Visit(JsonNode node)
        {
            if (node is JsonObject obj)
            {
                if (obj["$ref"] is JsonValue reference)
                {
                    var name = reference.GetValue<string>()["#/$defs/".Length..];
                    if (reachable.Add(name)) Visit(definitions[name]!);
                }
                foreach (var (key, value) in obj)
                    if (key != "$defs" && value is not null) Visit(value);
            }
            else if (node is JsonArray array)
                foreach (var item in array)
                    if (item is not null) Visit(item);
        }
    }
}
