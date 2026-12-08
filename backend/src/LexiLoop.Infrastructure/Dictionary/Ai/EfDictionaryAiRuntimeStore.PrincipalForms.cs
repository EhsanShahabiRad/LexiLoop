using System.Text.Json;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore
{
    private static bool AddAtomicForm(LexiLoopDbContext db, WordLexeme owner, DictionaryAiAtomicForm form, Guid source)
    {
        if (owner.Forms.Any(f => f.NormalizedFormText == Word.Normalize(form.FormText) && f.FormType == form.FormType
            && f.Mood == form.Mood && f.Tense == form.Tense && f.GrammaticalPerson == form.Person && f.GrammaticalNumber == form.Number))
            return false;
        db.WordForms.Add(owner.AddForm(form.FormType,form.FormText,form.Tense,form.Mood,form.Person,form.Number,sourceId:source));
        return true;
    }

    private async Task ReconcilePrincipalFormsAsync(LexiLoopDbContext db, DictionaryResolutionRequest request, CancellationToken token)
    {
        if (request.QueryLanguage != "de" || request.Text.Any(char.IsWhiteSpace)) return;
        var search = Word.NormalizeSearch(request.Text);
        // Bound discovery to profiles containing the queried atomic value, then validate the typed owner/state/provenance.
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT p.word_lexeme_id AS "Value"
            FROM word_grammar_profiles p
            JOIN word_lexemes l ON l.id=p.word_lexeme_id
            JOIN words w ON w.id=l.word_id
            JOIN languages lang ON lang.id=w.language_id AND lang.code='de'
            JOIN parts_of_speech pos ON pos.id=l.part_of_speech_id AND pos.code='verb'
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(p.features_json->'profile'->'principalParts')='array'
                THEN p.features_json->'profile'->'principalParts' ELSE '[]'::jsonb END) f
            CROSS JOIN LATERAL jsonb_array_elements_text(CASE WHEN jsonb_typeof(f->'values')='array'
                THEN f->'values' ELSE '[]'::jsonb END) v(value)
            WHERE p.profile_type='verb' AND p.features_json->>'schemaVersion'={DictionaryAiGrammarContract.SchemaVersion}
              AND f->>'assessmentStatus'='known' AND f->>'key' IN ('infinitive','present_3sg','preterite','past_participle')
              AND lower(normalize(v.value,NFC))={search}
            LIMIT 65
            """).ToArrayAsync(token);
        if (ids.Length > 64) throw new DictionaryAiProviderException("context_limit");
        var (_,reference) = await LanguagesAsync(db,token);
        foreach (var id in ids)
        {
            var owner = (await GraphAsync(db,id,token))!;
            var state = owner.ComponentStates.SingleOrDefault(s => s.ComponentType == DictionaryComponentType.GrammarMorphology
                && s.WordSenseId is null && s.ReferenceLanguageId is null);
            if (state is null || state.ReviewedRevision != state.ContentRevision
                || state.ReviewStatus is not (DictionaryComponentReviewStatus.AiReviewed or DictionaryComponentReviewStatus.HumanVerified)
                || state.CompletenessProfileVersion != "de-verb-v1" || !state.LastReviewSourceId.HasValue
                || state.NextReviewAtUtc <= clock.UtcNow || BlockedCore(owner,reference)
                || await CoverageConflictAsync(db,owner.Id,null,clock.UtcNow,token)
                || await CorrectionAdmissionAsync(db,owner.Id,reference,token) is not null) continue;
            var identity = ReadIdentity(owner);
            if (identity is null) continue;
            try
            {
                await ValidateQueryOwnerEvidenceAsync(db,owner,identity,false,token);
                foreach (var profile in owner.GrammarProfiles.Where(p => p.ProfileType == "verb" && p.FeaturesJson is not null))
                {
                    var stored = JsonSerializer.Deserialize<StoredGrammar>(profile.FeaturesJson!,Json);
                    if (stored?.SchemaVersion != DictionaryAiGrammarContract.SchemaVersion || stored.Profile?.PrincipalParts is null) continue;
                    var principal = new DictionaryAiGrammarProfile([],stored.Profile.PrincipalParts,[],[]);
                    var check = new DictionaryVerbGrammarSectionRequest(owner.Word.Text,"de","de","en","de-verb-v1",
                        identity.VariantCode,new("principal_parts"),new(new("owner",owner.Word.Text,"verb",Kind(owner.EntryKind),[]),[],[]));
                    DictionaryLazyContract.ValidateResult(check,new DictionaryVerbGrammarSectionResult(DictionaryLazyContract.GrammarSchema,
                        "grammar_morphology","completed",new([],[],[],principal),[],null));
                    if (!DictionaryVerbPrincipalForms.From(principal,owner.Word.Text).Any(f => Word.NormalizeSearch(f.FormText)==search)) continue;
                    var changed = false;
                    foreach (var feature in principal.PrincipalParts)
                    {
                        var source = stored.Contributions?.LastOrDefault(c => c?.Additions?.PrincipalParts?.Any(f =>
                            DictionaryAiCoreQualityContract.Payload(f)==DictionaryAiCoreQualityContract.Payload(feature)) == true)?.SourceId ?? profile.SourceId;
                        if (source is null || !await db.DictionarySources.AnyAsync(s => s.Id == source,token)) continue;
                        foreach (var form in DictionaryVerbPrincipalForms.From(new([], [feature], [], []),owner.Word.Text))
                            changed |= AddAtomicForm(db,owner,form,source.Value);
                    }
                    if (changed) await UpdateLazyStateAsync(db,state,state.LastReviewSourceId.Value,true,false,false,token);
                }
            }
            catch (Exception e) when (e is JsonException or DictionaryAiContractException or DictionaryAiProviderException or ArgumentException or InvalidOperationException)
            { /* Unusable legacy evidence is not permission to guess a binding. */ }
        }
        await db.SaveChangesAsync(token);
    }
}
