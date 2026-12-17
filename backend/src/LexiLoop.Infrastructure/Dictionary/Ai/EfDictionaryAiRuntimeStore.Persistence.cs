using System.Data;
using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    public async Task CommitAsync(DictionaryAiStageWork work, object result, CancellationToken cancellationToken)
    {
        try
        {
            await CommitCoreAsync(work, result, cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException || FindDatabaseException(exception) is not null)
        {
            throw new DictionaryAiProviderException("persistence_unavailable");
        }
    }

    private async Task CommitCoreAsync(DictionaryAiStageWork work, object result, CancellationToken cancellationToken)
    {
        DictionaryAiRuntimeValidation.Validate(work, result);
        result = DictionaryAiCoreQualityContract.FreezeForPersistence(work, result);
        if (!bindings.TryGetValue(work.Permit.WorkItemId, out var binding)
            || !ReferenceEquals(binding.Work, work) || binding.Finished || binding.Committed)
        {
            throw new DictionaryAiProviderException("work_not_owned");
        }

        await using var db = Open();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAsync(db, cancellationToken);
        foreach (var active in bindings.Values.Where(value => !value.Finished))
        {
            if (!await OwnedAsync(db, active.Work, cancellationToken))
            {
                throw new DictionaryAiProviderException("work_not_owned");
            }
        }

        if (!await UnchangedAsync(db, binding, cancellationToken))
        {
            throw new DictionaryAiProviderException("revision_conflict");
        }

        var (learning, reference) = await LanguagesAsync(db, cancellationToken);
        var request = new LexiLoop.Application.Dictionary.DictionaryResolutionRequest(
            work.Scope.QueryText, work.Scope.QueryLanguage, "de", "en");
        var freshRequest = work.LexemeId.HasValue
            ? BuildRequest(request, (await GraphAsync(db, work.LexemeId.Value, cancellationToken))!, work.Scope.Stage, reference)
            : new DictionaryAiQueryResolutionRequest(work.Scope.QueryText, work.Scope.QueryLanguage,
                "de", "en", "de-verb-v1", []);
        if (work.Request is DictionaryAiIdentityStageRequest)
            freshRequest = BuildIdentityRequest(request,
                (await GraphAsync(db, work.LexemeId!.Value, cancellationToken))!, work.Scope.Stage, reference);
        else if (work.Request is DictionaryAiIdentityQueryRequest)
            freshRequest = work.Request;
        DictionaryAiRuntimeValidation.Validate(work with { Request = freshRequest }, result);
        DictionaryAiCoreQualityContract.RequireApproval(work, result);
        var source = await SourceAsync(db, work, cancellationToken);
        IReadOnlyList<(DictionaryAiIdentityCandidate Candidate, Guid Owner)> identityMappings = [];
        var identityAware = DictionaryAiIdentityContract.IsIdentity(work.Scope.SchemaVersion);
        if (result is DictionaryAiIdentityQueryResult identityResult)
        {
            identityMappings = await CommitIdentitiesAsync(db, identityResult, work, learning, reference, source.Id, cancellationToken);
        }
        else if (result is DictionaryAiQueryResolutionResult query)
        {
            foreach (var candidate in query.Data!.Candidates)
            {
                if (candidate.PartOfSpeechCode != "verb")
                {
                    throw new DictionaryAiProviderException("unsupported_profile");
                }

                var lexeme = await EnsureIdentityAsync(db, candidate.Lemma, learning, "verb", candidate.EntryKind, source.Id, cancellationToken);
                if (candidate.MatchType == "inflected_form" && work.Scope.QueryLanguage == "de"
                    && !work.Scope.QueryText.Any(char.IsWhiteSpace)
                    && !lexeme.Forms.Any(form => form.SearchText == Word.NormalizeSearch(work.Scope.QueryText)))
                {
                    db.WordForms.Add(lexeme.AddForm("inflected", work.Scope.QueryText, sourceId: source.Id));
                }

                await EnsureStatesAsync(db, lexeme, "sense_inventory", reference, cancellationToken);
            }
        }
        else
        {
            var lexeme = await GraphAsync(db, work.LexemeId!.Value, cancellationToken)
                ?? throw new DictionaryAiProviderException("revision_conflict");
            var semantic = identityAware ? DictionaryAiIdentityContract.SemanticResult(result) : result;
            var additions = semantic switch
            {
                DictionaryAiSenseInventoryResult response => AddSenses(db, lexeme, response, learning, source.Id),
                DictionaryAiTranslationCompletionResult response => await AddTranslationsAsync(
                    db, lexeme, response, reference, source.Id, cancellationToken, identityAware),
                DictionaryAiGrammarResult response => await AddGrammarAsync(db, lexeme, response, source.Id, cancellationToken),
                DictionaryAiLexicalRelationsResult response => AddRelations(db, lexeme, response, learning, source.Id),
                DictionaryAiPronunciationResult response => AddPronunciations(db, lexeme, response, learning, source.Id),
                _ => throw new DictionaryAiProviderException("unsupported_stage")
            };
            await db.SaveChangesAsync(cancellationToken);
            var type = work.Scope.Stage switch
            {
                "sense_inventory" => DictionaryComponentType.SenseInventory,
                "translation_completion" => DictionaryComponentType.Translations,
                "grammar_morphology" => DictionaryComponentType.GrammarMorphology,
                "lexical_relations" => DictionaryComponentType.LexicalRelations,
                _ => DictionaryComponentType.Pronunciations
            };
            var coverage = type is DictionaryComponentType.SenseInventory or DictionaryComponentType.Translations
                ? DictionaryComponentCoverageStatus.Usable
                : Complete(semantic, lexeme) ? DictionaryComponentCoverageStatus.Complete : DictionaryComponentCoverageStatus.Partial;
            var now = clock.UtcNow;
            await db.DictionaryComponentStates.Where(state => binding.OwnedStates.Contains(state.Id))
                .ExecuteUpdateAsync(set => set.SetProperty(state => state.ContentRevision, state => state.ContentRevision + (additions || state.CompletenessProfileVersion != "de-verb-v1" ? 1 : 0))
                    .SetProperty(state => state.CoverageStatus, coverage)
                    .SetProperty(state => state.CompletenessProfileVersion, "de-verb-v1").SetProperty(state => state.UpdatedAtUtc, now), cancellationToken);
            if (additions && type == DictionaryComponentType.SenseInventory)
            {
                await db.DictionaryComponentStates.Where(state => state.WordLexemeId == lexeme.Id
                    && (state.ComponentType == DictionaryComponentType.GrammarMorphology || state.ComponentType == DictionaryComponentType.LexicalRelations))
                    .ExecuteUpdateAsync(set => set.SetProperty(state => state.ContentRevision, state => state.ContentRevision + 1)
                        .SetProperty(state => state.CoverageStatus, DictionaryComponentCoverageStatus.Partial)
                        .SetProperty(state => state.UpdatedAtUtc, now), cancellationToken);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await db.DictionaryAiWorkItems.Where(item => item.Id == work.Permit.WorkItemId
            && item.LeaseToken == work.Permit.LeaseToken && item.Status == DictionaryAiWorkStatus.InProgress)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.ProviderSourceId, source.Id), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        binding.Committed = true;
        foreach (var mapping in identityMappings) identityOwners[mapping.Candidate] = mapping.Owner;
    }

    private async Task<DictionarySource> SourceAsync(LexiLoopDbContext db, DictionaryAiStageWork work, CancellationToken token)
    {
        var prompt = OpenAiDictionaryPolicy.Prompt(work.Scope.SchemaVersion, models);
        var limits = OpenAiDictionaryPolicy.Limits(work.Scope.SchemaVersion);
        var profile = OpenAiDictionaryPolicy.ModelFor(work.Scope.SchemaVersion, models: models);
        var version = $"{profile.Model}|{prompt}|{work.Scope.SchemaVersion}|de-verb-v1|{limits}|{OpenAiDictionaryPolicy.ModelRoutingVersion}"
            + "|settings:" + JsonSerializer.Serialize(profile, Json);
        var source = await db.DictionarySources.SingleOrDefaultAsync(item => item.Name == "OpenAI dictionary" && item.Version == version, token);
        if (source is null)
        {
            source = new("OpenAI dictionary", DictionarySourceKind.Generated, version,
                attribution: JsonSerializer.Serialize(new
                {
                    provider = "OpenAI", model = profile.Model, reasoningEffort = profile.ReasoningEffort,
                    modelProfile = profile,
                    modelRoutingVersion = OpenAiDictionaryPolicy.ModelRoutingVersion,
                    promptVersion = prompt, work.Scope.SchemaVersion,
                    work.Scope.CompletenessProfileVersion, limitsVersion = limits
                }, Json));
            db.DictionarySources.Add(source);
        }

        return source;
    }

    private static async Task<WordLexeme> EnsureIdentityAsync(LexiLoopDbContext db, string lemma, Guid language,
        string part, string kind, Guid source, CancellationToken token)
    {
        var text = Word.Normalize(lemma);
        var word = db.Words.Local.SingleOrDefault(item => item.LanguageId == language && item.NormalizedText == text)
            ?? await db.Words.SingleOrDefaultAsync(item => item.LanguageId == language && item.NormalizedText == text, token);
        if (word is null)
        {
            word = new(text, language);
            db.Words.Add(word);
        }

        var partId = await db.PartsOfSpeech.Where(item => item.Code == part).Select(item => item.Id).SingleAsync(token);
        var entry = Enum.Parse<LexicalEntryKind>(kind, true);
        var existing = await db.WordLexemes.Where(item => item.WordId == word.Id
            && item.PartOfSpeechId == partId && item.EntryKind == entry).ToArrayAsync(token);
        if (existing.Length > 1)
        {
            throw new DictionaryAiProviderException("ambiguous_canonical_identity");
        }

        if (existing.Length == 1)
        {
            return (await GraphAsync(db, existing[0].Id, token))!;
        }

        var local = db.WordLexemes.Local.SingleOrDefault(item => item.WordId == word.Id && item.PartOfSpeechId == partId && item.EntryKind == entry);
        if (local is not null)
        {
            return local;
        }

        var lexeme = word.AddLexeme(partId, entry, $"ai:{word.Id:N}:{partId:N}:{kind}", sourceId: source);
        db.WordLexemes.Add(lexeme);
        return lexeme;
    }

    private bool AddSenses(LexiLoopDbContext db, WordLexeme lexeme, DictionaryAiSenseInventoryResult response, Guid language, Guid source)
    {
        var changed = false;
        foreach (var item in response.Data!.NewSenses)
        {
            if (lexeme.Senses.Any(sense => sense.NormalizedDefinitionText == Word.Normalize(item.DefinitionText)))
            {
                continue;
            }

            db.WordSenses.Add(lexeme.AddSense(language, item.DefinitionText, item.UsageNote, item.RegisterLabel,
                item.DomainLabel, displayOrder: lexeme.Senses.Select(sense => sense.DisplayOrder).DefaultIfEmpty(-1).Max() + 1, sourceId: source));
            changed = true;
        }

        return changed;
    }

    private async Task<bool> AddTranslationsAsync(LexiLoopDbContext db, WordLexeme lexeme,
        DictionaryAiTranslationCompletionResult response, Guid language, Guid source, CancellationToken token, bool identityAware = false)
    {
        var changed = false;
        foreach (var item in response.Data!.NewTranslations)
        {
            var sense = lexeme.Senses.Single(value => value.Id == Id(item.SenseRef));
            if (sense.Translations.Any(value => value.TargetLanguageId == language && value.NormalizedTranslationText == SenseTranslation.Normalize(item.TranslationText)))
            {
                continue;
            }

            Word? target = null;
            WordLexeme? targetLexeme = null;
            if (item.TargetLookup is not null)
            {
                var lookup = item.TargetLookup;
                if (lookup.PartOfSpeechCode is not null && !identityAware)
                {
                    targetLexeme = await EnsureIdentityAsync(db, lookup.Lemma, language, lookup.PartOfSpeechCode, lookup.EntryKind!, source, token);
                    target = targetLexeme.Word;
                    foreach (var form in lookup.Forms)
                    {
                        if (!targetLexeme.Forms.Any(value => value.NormalizedFormText == Word.Normalize(form.FormText) && value.FormType == form.FormType))
                        {
                            db.WordForms.Add(targetLexeme.AddForm(form.FormType, form.FormText, sourceId: source));
                        }
                    }
                }
                else
                {
                    var text = Word.Normalize(lookup.Lemma);
                    target = db.Words.Local.SingleOrDefault(value => value.LanguageId == language && value.NormalizedText == text)
                        ?? await db.Words.SingleOrDefaultAsync(value => value.LanguageId == language && value.NormalizedText == text, token);
                    if (target is null)
                    {
                        target = new(text, language);
                        db.Words.Add(target);
                    }
                }
            }

            db.SenseTranslations.Add(sense.AddTranslation(language, item.TranslationText, target, targetLexeme,
                item.UsageNote, item.RegisterLabel, displayOrder: sense.Translations.Select(value => value.DisplayOrder).DefaultIfEmpty(-1).Max() + 1, sourceId: source));
            changed = true;
        }

        return changed;
    }

    private async Task<bool> AddGrammarAsync(LexiLoopDbContext db, WordLexeme lexeme,
        DictionaryAiGrammarResult response, Guid source, CancellationToken token, bool completeUnknown = false)
    {
        var changed = false;
        foreach (var form in response.Data!.AtomicForms.Concat(DictionaryVerbPrincipalForms.From(response.Data.Additions,lexeme.Word.Text)))
        {
            changed |= AddAtomicForm(db,lexeme,form,source);
        }

        var additions = response.Data.Additions with
        {
            SenseValency = response.Data.Additions.SenseValency.Select(item => item with { SenseRef = Id(item.SenseRef).ToString() }).ToArray()
        };
        if (additions.Classification.Count + additions.PrincipalParts.Count + additions.ActiveParadigms.Count + additions.SenseValency.Count == 0)
        {
            return changed;
        }

        var profile = lexeme.GrammarProfiles.SingleOrDefault(item => item.ProfileType == "verb");
        var old = profile is null ? new DictionaryAiGrammarProfile([], [], [], []) : ReadGrammar(profile);
        if (profile is not null)
        {
            old = old with { SenseValency = old.SenseValency.Select(item => item with { SenseRef = Id(item.SenseRef).ToString() }).ToArray() };
        }

        if (completeUnknown)
        {
            old = old with
            {
                Classification = old.Classification.Where(o => o.AssessmentStatus != "unknown" || !additions.Classification.Any(n => n.Key == o.Key)).ToArray(),
                PrincipalParts = old.PrincipalParts.Where(o => o.AssessmentStatus != "unknown" || !additions.PrincipalParts.Any(n => n.Key == o.Key)).ToArray(),
                ActiveParadigms = old.ActiveParadigms.Where(o => o.AssessmentStatus != "unknown" || !additions.ActiveParadigms.Any(n => n.Mood == o.Mood && n.Tense == o.Tense && n.Person == o.Person && n.Number == o.Number)).ToArray(),
                SenseValency = old.SenseValency.Where(o => o.AssessmentStatus != "unknown" || !additions.SenseValency.Any(n => n.SenseRef == o.SenseRef)).ToArray()
            };
        }
        var merged = new DictionaryAiGrammarProfile([.. old.Classification, .. additions.Classification],
            [.. old.PrincipalParts, .. additions.PrincipalParts], [.. old.ActiveParadigms, .. additions.ActiveParadigms],
            [.. old.SenseValency, .. additions.SenseValency]);
        var contributions = profile?.FeaturesJson is null ? new List<GrammarContribution>()
            : JsonSerializer.Deserialize<StoredGrammar>(profile.FeaturesJson, Json)?.Contributions?.ToList() ?? [];
        contributions.Add(new(source, additions));
        var json = JsonSerializer.Serialize(new StoredGrammar(DictionaryAiGrammarContract.SchemaVersion, merged, contributions), Json);
        if(completeUnknown && profile?.FeaturesJson is not null)
        {
            var retained=System.Text.Json.Nodes.JsonNode.Parse(profile.FeaturesJson) as System.Text.Json.Nodes.JsonObject
                ?? throw new DictionaryAiProviderException("context_changed");
            var updated=System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            foreach(var field in new[]{"schemaVersion","profile","contributions"})retained[field]=updated[field]?.DeepClone();
            json=retained.ToJsonString(Json);
        }
        if (profile is null)
        {
            db.WordGrammarProfiles.Add(lexeme.AddGrammarProfile("verb", featuresJson: json, sourceId: source));
        }
        else
        {
            await db.WordGrammarProfiles.Where(item => item.Id == profile.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.FeaturesJson, json), token);
            db.Entry(profile).Property(item => item.FeaturesJson).CurrentValue = json;
            db.Entry(profile).Property(item => item.FeaturesJson).IsModified = false;
        }

        return true;
    }

    private bool AddRelations(LexiLoopDbContext db, WordLexeme lexeme,
        DictionaryAiLexicalRelationsResult response, Guid language, Guid source)
    {
        var changed = false;
        foreach (var assessment in response.Data!.Assessments)
        {
            var sense = lexeme.Senses.Single(item => item.Id == Id(assessment.SenseRef));
            foreach (var target in assessment.Additions)
            {
                if (lexeme.LexicalRelations.Any(item => item.SourceSenseId == sense.Id && item.RelationType == assessment.RelationType
                    && item.NormalizedTargetText == Word.Normalize(target.TargetText) && item.TargetLanguageId == language))
                {
                    continue;
                }

                db.LexicalRelations.Add(lexeme.AddLexicalRelation(assessment.RelationType, language, target.TargetText, sense,
                    featuresJson: JsonSerializer.Serialize(new RelationDetails(target.UsageNote, target.RegisterLabel), Json),
                    displayOrder: lexeme.LexicalRelations.Count, sourceId: source));
                changed = true;
            }
        }

        return changed;
    }

    private bool AddPronunciations(LexiLoopDbContext db, WordLexeme lexeme,
        DictionaryAiPronunciationResult response, Guid language, Guid source)
    {
        var changed = false;
        foreach (var item in response.Data!.NewPronunciations)
        {
            var formId = item.FormRef is null ? (Guid?)null : Id(item.FormRef);
            if (lexeme.Pronunciations.Any(value => value.WordFormId == formId && value.Ipa == item.Ipa
                && value.Accent == item.Accent && value.Region == item.Region && value.NormalizedText == Word.Normalize(item.Text)))
            {
                continue;
            }

            db.Pronunciations.Add(lexeme.AddPronunciation(item.Text, language,
                formId.HasValue ? lexeme.Forms.Single(form => form.Id == formId) : null, item.Ipa, item.Accent, item.Region,
                featuresJson: item.MaterialDifferenceNote is null ? null : JsonSerializer.Serialize(new { item.MaterialDifferenceNote }, Json), sourceId: source));
            changed = true;
        }

        return changed;
    }

    private bool Complete(object result, WordLexeme lexeme) => result switch
    {
        DictionaryAiLexicalRelationsResult response => response.Data!.Assessments.All(item => item.AssessmentStatus == "assessed"),
        DictionaryAiPronunciationResult => true,
        DictionaryAiGrammarResult => GrammarComplete(lexeme),
        _ => false
    };

    private bool GrammarComplete(WordLexeme lexeme)
    {
        var entity = lexeme.GrammarProfiles.SingleOrDefault(item => item.ProfileType == "verb");
        if (entity is null)
        {
            return false;
        }

        var profile = ReadGrammar(entity);
        bool Assessed(string status) => status is "known" or "not_applicable";
        var classification = new[] { "conjugation_class", "separability", "reflexivity", "auxiliary_selection", "verb_kind" };
        var principal = new[] { "infinitive", "present_3sg", "preterite", "past_participle", "auxiliary" };
        if (classification.Any(key => !profile.Classification.Any(item => item.Key == key && Assessed(item.AssessmentStatus)))
            || principal.Any(key => !profile.PrincipalParts.Any(item => item.Key == key && Assessed(item.AssessmentStatus)))
            || lexeme.Senses.Any(sense => !profile.SenseValency.Any(item => Id(item.SenseRef) == sense.Id && (item.AssessmentStatus == "not_applicable" || item.AssessmentStatus == "known"
                    && item.Transitivity is not null && item.Auxiliaries.Count > 0
                    && item.Complements.All(value => value.Requirement != "unknown")))))
        {
            return false;
        }

        var moods = new Dictionary<string, string[]>
        {
            ["indicative"] = ["present", "preterite", "perfect", "pluperfect", "future_i", "future_ii"],
            ["subjunctive_i"] = ["present", "perfect", "future_i", "future_ii"],
            ["subjunctive_ii"] = ["preterite", "pluperfect", "wuerde_present", "wuerde_perfect"]
        };
        foreach (var mood in moods)
        foreach (var tense in mood.Value)
        foreach (var person in new[] { "first", "second", "third" })
        foreach (var number in new[] { "singular", "plural" })
        {
            if (!profile.ActiveParadigms.Any(item => item.Mood == mood.Key && item.Tense == tense
                && item.Person == person && item.Number == number && Assessed(item.AssessmentStatus)))
            {
                return false;
            }
        }

        return new (string Person, string? Number)[] { ("second", "singular"), ("second", "plural"), ("formal", null) }
            .All(slot => profile.ActiveParadigms.Any(item => item.Mood == "imperative" && item.Tense == "present"
                && item.Person == slot.Person && item.Number == slot.Number && Assessed(item.AssessmentStatus)));
    }

    private sealed record GrammarContribution(Guid SourceId, DictionaryAiGrammarProfile Additions);
}
