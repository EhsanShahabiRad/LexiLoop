using System.Data;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed partial class EfDictionaryAiRuntimeStore : IDictionaryCorrectionCaptureStore, IDictionaryUncertaintyCaptureStore
{
    private readonly Dictionary<Guid, CapturedCorrection> capturedCorrections = [];

    public Task<DictionaryCorrectionCaptureResult> CaptureAsync(
        DictionaryAiStageWork work, DictionaryAiReviewRequired review, CancellationToken cancellationToken) =>
        CaptureReviewAsync(work, review.Work, review.CaptureId, review.Provenance,
            DictionaryCorrectionContract.Payload(review.Suggestions), review.Suggestions.Select(item => item.TargetRef).ToArray(),
            cancellationToken);

    public Task<DictionaryCorrectionCaptureResult> CaptureUncertaintyAsync(
        DictionaryAiStageWork work, DictionaryAiUncertaintyReviewRequired review, CancellationToken cancellationToken) =>
        CaptureReviewAsync(work, review.Work, review.CaptureId, review.Provenance,
            DictionaryUncertaintyReviewContract.Payload(work, review.FailureDetails), review.FailureDetails.AffectedRefs,
            cancellationToken);

    private async Task<DictionaryCorrectionCaptureResult> CaptureReviewAsync(DictionaryAiStageWork work,
        DictionaryAiStageWork sourceWork, Guid captureId, DictionaryCorrectionProvenance provenance,
        string payload, IReadOnlyList<string> targetRefs, CancellationToken cancellationToken)
    {
        if (!ReferenceEquals(sourceWork, work)
            || !bindings.TryGetValue(work.Permit.WorkItemId, out var binding)
            || !ReferenceEquals(binding.Work, work) || binding.CorrectionBaseSnapshot is null)
            return new("unavailable");

        if (OwnsQueryWork(work.Scope) && await QueryPermitAsync(work.Scope, cancellationToken) is null)
            return new("stale_context");
        var knownTargets = CorrectionReferenceMap(binding.CorrectionBaseSnapshot);
        if (targetRefs.Any(reference => !knownTargets.ContainsKey(reference)))
            return new("unavailable");
        if (capturedCorrections.TryGetValue(captureId, out var cached))
            return cached.WorkItemId == work.Permit.WorkItemId && cached.Payload == payload
                && cached.Provenance == provenance ? cached.Result : new("unavailable");
        try
        {
            return await RetryCoverageAsync(async () =>
            {
                await using var db = Open();
                await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                await LockAsync(db, cancellationToken);
                var (_, reference) = await LanguagesAsync(db, cancellationToken);
                var operation = CorrectionOperation(work.Request);
                var known = await db.DictionaryCorrectionProposalRevisions.Include(item => item.Proposal)
                    .SingleOrDefaultAsync(item => item.CaptureId == captureId, cancellationToken);
                if (known is not null)
                {
                    if (known.Proposal.WordLexemeId != work.LexemeId || known.Proposal.ReferenceLanguageId != reference
                        || known.Proposal.OperationKind != operation
                        || !SameCorrectionBase(known.Proposal.BaseSnapshot, binding.CorrectionBaseSnapshot)
                        || !SameCorrectionPayload(known.ProposalPayload, known.Proposal.BaseSnapshot, payload, binding.CorrectionBaseSnapshot)
                        || !SameProvenance(known, provenance, work))
                        return new DictionaryCorrectionCaptureResult("unavailable");
                    return new("duplicate", known.ProposalId, known.Id);
                }

                if (binding.Finished || binding.Committed || !await OwnedAsync(db, work, cancellationToken)
                    || !await UnchangedAsync(db, binding, cancellationToken))
                    return new("stale_context");
                var lexeme = await GraphAsync(db, work.LexemeId!.Value, cancellationToken);
                if (lexeme is null) return new("stale_context");
                if (work.Request is DictionaryAiIdentityStageRequest identityRequest)
                {
                    if (queryWorks.TryGetValue(work.Permit.WorkItemId, out var queryWork))
                    {
                        var effective = await QueryEffectiveIdentityAsync(db, queryWork.RootId, lexeme, null, cancellationToken);
                        if (effective != identityRequest.LexicalIdentity) return new("stale_context");
                    }
                    else
                        await ValidateQueryOwnerEvidenceAsync(db, lexeme, identityRequest.LexicalIdentity, false, cancellationToken);
                }
                var current = await CorrectionBaseAsync(db, CurrentCorrectionWork(work, lexeme, reference),
                    reference, cancellationToken);
                if (!SameCorrectionBase(binding.CorrectionBaseSnapshot, current))
                    return new("stale_context");

                var parent = await db.DictionaryCorrectionProposals.Include(item => item.Revisions)
                    .SingleOrDefaultAsync(item => item.WordLexemeId == lexeme.Id
                        && item.ReferenceLanguageId == reference && item.OperationKind == operation
                        && (item.Status == DictionaryCorrectionStatus.Pending || item.Status == DictionaryCorrectionStatus.Approved), cancellationToken);
                if (parent?.Status == DictionaryCorrectionStatus.Approved) return new("stale_context");
                if (parent is not null && !SameCorrectionBase(parent.BaseSnapshot, current))
                {
                    parent.MarkStale(DictionaryCorrectionStaleReason.CanonicalContextChanged, clock.UtcNow);
                    await db.SaveChangesAsync(cancellationToken);
                    parent = null;
                }

                DictionaryCorrectionProposalRevision? revision = parent?.Revisions.FirstOrDefault(item =>
                    SameCorrectionPayload(item.ProposalPayload, parent.BaseSnapshot, payload, binding.CorrectionBaseSnapshot));
                var duplicate = revision is not null;
                if (!duplicate)
                {
                    if (parent is null && await db.DictionaryCorrectionProposals.CountAsync(cancellationToken)
                        >= DictionaryCorrectionContract.MaximumAggregates
                        || parent is not null && parent.Revisions.Count >= DictionaryCorrectionContract.MaximumRevisions)
                        return new("capacity_exhausted");
                    await RequireCorrectionJsonSizeAsync(db, payload, DictionaryCorrectionContract.MaximumSuggestionBytes, cancellationToken);
                    if (parent is null)
                    {
                        parent = new(lexeme.Id, reference, operation, binding.CorrectionBaseSnapshot, clock.UtcNow);
                        db.DictionaryCorrectionProposals.Add(parent);
                    }

                    revision = parent.AddObservation(captureId, work.Permit.WorkItemId, payload,
                        provenance.ProviderId, provenance.ConfiguredModel, provenance.ReturnedModel,
                        provenance.PromptVersion, work.Scope.SchemaVersion, work.Scope.CompletenessProfileVersion,
                        provenance.LimitsVersion, clock.UtcNow);
                    db.DictionaryCorrectionProposalRevisions.Add(revision);
                    await db.SaveChangesAsync(cancellationToken);
                }

                var now = clock.UtcNow;
                var finished = await db.DictionaryAiWorkItems.Where(item => item.Id == work.Permit.WorkItemId
                    && item.Status == DictionaryAiWorkStatus.InProgress && item.LeaseToken == work.Permit.LeaseToken
                    && item.LeaseExpiresAtUtc > now)
                    .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, DictionaryAiWorkStatus.Failed)
                        .SetProperty(item => item.LastFailureCode, "correction_required")
                        .SetProperty(item => item.CompletedAtUtc, now).SetProperty(item => item.UpdatedAtUtc, now)
                        .SetProperty(item => item.RetentionExpiresAtUtc, now.AddDays(7))
                        .SetProperty(item => item.LeaseToken, (Guid?)null)
                        .SetProperty(item => item.LeaseExpiresAtUtc, (DateTime?)null), cancellationToken);
                if (finished != 1 || clock.UtcNow >= work.Permit.DeadlineUtc)
                    throw new DictionaryAiProviderException("work_not_owned");
                await transaction.CommitAsync(cancellationToken);
                binding.Finished = true;
                var result = new DictionaryCorrectionCaptureResult(duplicate ? "duplicate" : "stored", parent!.Id, revision!.Id);
                capturedCorrections[captureId] = new(work.Permit.WorkItemId, payload, provenance, result);
                return result;
            }, cancellationToken);
        }
        catch (DictionaryAiProviderException exception) when (exception.ReasonCode == "persistence_unavailable")
        {
            try
            {
                await using var confirmation = Open();
                var (_, reference) = await LanguagesAsync(confirmation, cancellationToken);
                var committed = await confirmation.DictionaryCorrectionProposalRevisions.Include(item => item.Proposal)
                    .SingleOrDefaultAsync(item => item.CaptureId == captureId, cancellationToken);
                if (committed is not null && committed.Proposal.WordLexemeId == work.LexemeId
                    && committed.Proposal.ReferenceLanguageId == reference
                    && committed.Proposal.OperationKind == CorrectionOperation(work.Request)
                    && SameCorrectionBase(committed.Proposal.BaseSnapshot, binding.CorrectionBaseSnapshot)
                    && SameCorrectionPayload(committed.ProposalPayload, committed.Proposal.BaseSnapshot,
                        payload, binding.CorrectionBaseSnapshot)
                    && SameProvenance(committed, provenance, work))
                {
                    binding.Finished = true;
                    var result = new DictionaryCorrectionCaptureResult("duplicate", committed.ProposalId, committed.Id);
                    capturedCorrections[captureId] = new(work.Permit.WorkItemId, payload, provenance, result);
                    return result;
                }
            }
            catch (Exception confirmationFailure) when (confirmationFailure is DbUpdateException
                || FindDatabaseException(confirmationFailure) is not null)
            {
            }
            return new("unavailable");
        }
    }

    private static bool SameProvenance(DictionaryCorrectionProposalRevision revision,
        DictionaryCorrectionProvenance provenance, DictionaryAiStageWork work) =>
        (!revision.OriginWorkItemId.HasValue || revision.OriginWorkItemId == work.Permit.WorkItemId)
        && revision.ProviderId == provenance.ProviderId && revision.ConfiguredModel == provenance.ConfiguredModel
        && revision.ReturnedModel == provenance.ReturnedModel && revision.PromptVersion == provenance.PromptVersion
        && revision.ProviderSchemaVersion == work.Scope.SchemaVersion
        && revision.ProfileVersion == work.Scope.CompletenessProfileVersion && revision.LimitsVersion == provenance.LimitsVersion;

    private async Task<string?> CorrectionAdmissionAsync(
        LexiLoopDbContext db, Guid ownerId, Guid reference, CancellationToken token)
    {
        if (await db.DictionaryCorrectionProposals.CountAsync(token) >= DictionaryCorrectionContract.MaximumAggregates)
            return "correction_queue_full";
        var pending = await db.DictionaryCorrectionProposals.Include(item => item.Revisions)
            .Where(item => item.WordLexemeId == ownerId && item.ReferenceLanguageId == reference
                && (item.Status == DictionaryCorrectionStatus.Pending || item.Status == DictionaryCorrectionStatus.Approved)).ToArrayAsync(token);
        if (pending.Length == 0) return null;
        var lexeme = await GraphAsync(db, ownerId, token);
        var blocked = false;
        foreach (var proposal in pending)
        {
            if (proposal.ReviewVersion >= 65) { blocked = true; continue; }
            try
            {
                using var snapshot = JsonDocument.Parse(proposal.BaseSnapshot);
                if (snapshot.RootElement.GetProperty("profileVersion").GetString() != "de-verb-v1")
                {
                    proposal.MarkStale(DictionaryCorrectionStaleReason.ProfileChanged, clock.UtcNow);
                    continue;
                }
                var revision = proposal.Revisions.OrderByDescending(item => item.RevisionNumber).FirstOrDefault();
                if (lexeme is null || revision is null)
                    throw new DictionaryAiProviderException("correction_context_stale");
                DictionaryAiLexicalIdentity? scopedIdentity = null;
                if (DictionaryAiIdentityContract.IsIdentity(revision.ProviderSchemaVersion))
                {
                    scopedIdentity = CorrectionScopedIdentity(snapshot.RootElement.GetProperty("context"));
                    await ValidateQueryOwnerEvidenceAsync(db, lexeme, scopedIdentity, true, token);
                }
                var current = CurrentCorrectionWork(proposal.OperationKind, revision.ProviderSchemaVersion,
                    lexeme, reference, scopedIdentity,snapshot.RootElement.GetProperty("context"));
                var currentBase = await CorrectionBaseAsync(db, current, reference, token);
                if (SameCorrectionBase(proposal.BaseSnapshot, currentBase)) blocked = true;
                else proposal.MarkStale(DictionaryCorrectionStaleReason.CanonicalContextChanged, clock.UtcNow);
            }
            catch (Exception exception) when (FindDatabaseException(exception) is null
                && exception is JsonException or KeyNotFoundException or InvalidOperationException
                    or DictionaryAiContractException or DictionaryAiProviderException)
            {
                proposal.MarkStale(DictionaryCorrectionStaleReason.OwnerContextUnavailable, clock.UtcNow);
            }
        }

        await db.SaveChangesAsync(token);
        return blocked ? "correction_required" : null;
    }

    private DictionaryAiStageWork CurrentCorrectionWork(DictionaryAiStageWork work, WordLexeme lexeme, Guid reference) =>
        CurrentCorrectionWork(CorrectionOperation(work.Request), work.Scope.SchemaVersion, lexeme, reference,
            (work.Request as DictionaryAiIdentityStageRequest)?.LexicalIdentity,CorrectionContext(work.Request))
            with { Permit = work.Permit };

    private DictionaryAiStageWork CurrentCorrectionWork(DictionaryCorrectionOperationKind operation,
        string schema, WordLexeme lexeme, Guid reference, DictionaryAiLexicalIdentity? scopedIdentity = null, JsonElement? priorContext = null)
    {
        if(DictionaryLazyContract.IsLazy(schema))
        {
            var focus=priorContext??throw new DictionaryAiProviderException("context_changed");
            Guid? senseId=focus.GetProperty("_focusSenseId").ValueKind==JsonValueKind.Null?null:focus.GetProperty("_focusSenseId").GetGuid();
            var selector=focus.GetProperty("_selector").Deserialize<DictionaryGrammarSelector>(Json);
            var lazyStage=DictionaryLazyContract.IsSenseDetails(schema)?DictionaryAiStage.LexicalRelations:DictionaryAiStage.GrammarMorphology;
            var job=new DictionaryQueryJob(Guid.NewGuid(),DictionaryQueryJobPurpose.Optional,lazyStage,schema,null,null,
                lexeme.Id,clock.UtcNow,senseId,selector?.RequestKey??"details");
            var lazyBody=BuildLazyDetails(lexeme,job,reference);
            return new(new(KindText(lazyStage),schema,"de-verb-v1",lexeme.Word.Text,"de","de","en",Ref(lexeme.Id,"lexeme")),
                new(Guid.Empty,Guid.Empty,clock.UtcNow,clock.UtcNow),lazyBody,lexeme.Id);
        }
        var stage = operation == DictionaryCorrectionOperationKind.CoreCoverage ? "sense_inventory"
            : JsonNamingPolicy.SnakeCaseLower.ConvertName(operation.ToString());
        var request = new DictionaryResolutionRequest(lexeme.Word.Text, "de", "de", "en");
        object body = operation == DictionaryCorrectionOperationKind.CoreCoverage
            ? BuildCoverageRequest(lexeme, reference) : BuildRequest(request, lexeme, stage, reference);
        if (DictionaryAiIdentityContract.IsIdentity(schema))
        {
            var identity = scopedIdentity ?? ReadIdentity(lexeme)
                ?? throw new DictionaryAiProviderException("unsupported_identity");
            body = schema == DictionaryCoreCoverageDiagnosticsContract.SchemaVersion
                ? BuildQueryCoverageRequest(lexeme, reference, identity, schema)
                : DictionaryAiIdentityStageRequest.Create(body, identity);
        }
        return new(new(stage, schema, "de-verb-v1", request.Text, "de", "de", "en", Ref(lexeme.Id, "lexeme")),
            new(Guid.Empty, Guid.Empty, clock.UtcNow, clock.UtcNow), body, lexeme.Id);
    }

    private static DictionaryAiLexicalIdentity CorrectionScopedIdentity(JsonElement context)
    {
        var owner = context.TryGetProperty("lexeme", out var lexeme) ? lexeme : context;
        var identity = owner.GetProperty("lexicalIdentity").Deserialize<DictionaryAiLexicalIdentity>(IdentityJson)
            ?? throw new DictionaryAiProviderException("unsupported_identity");
        identity.Validate();
        return identity;
    }

    private async Task<string> CorrectionBaseAsync(
        LexiLoopDbContext db, DictionaryAiStageWork work, Guid reference, CancellationToken token)
    {
        var lexeme = await GraphAsync(db, work.LexemeId!.Value, token)
            ?? throw new DictionaryAiProviderException("canonical_identity_required");
        var context = CorrectionContext(work.Request);
        var supplied = new HashSet<string>(StringComparer.Ordinal);
        CollectCorrectionReferences(context, supplied);
        var targets = new Dictionary<Guid, CorrectionTarget>
        {
            [lexeme.Id] = new(Ref(lexeme.Id, "lexeme"), "word_lexeme", lexeme.Id, lexeme.Id, null, lexeme.Word.LanguageId)
        };
        foreach (var sense in lexeme.Senses)
        {
            targets[sense.Id] = new(Ref(sense.Id, "sense"), "word_sense", sense.Id, lexeme.Id, sense.Id, sense.DefinitionLanguageId);
            foreach (var translation in sense.Translations.Where(item => item.TargetLanguageId == reference))
                targets[translation.Id] = new(Ref(translation.Id, "translation"), "sense_translation",
                    translation.Id, lexeme.Id, sense.Id, translation.TargetLanguageId);
        }
        foreach (var form in lexeme.Forms)
            targets[form.Id] = new(Ref(form.Id, "form"), "word_form", form.Id, lexeme.Id, null, lexeme.Word.LanguageId);
        foreach (var profile in lexeme.GrammarProfiles)
            targets[profile.Id] = new(Ref(profile.Id, "profile"), "word_grammar_profile", profile.Id, lexeme.Id, null, lexeme.Word.LanguageId);
        foreach (var pronunciation in lexeme.Pronunciations)
            targets[pronunciation.Id] = new(Ref(pronunciation.Id, "pronunciation"), "pronunciation",
                pronunciation.Id, lexeme.Id, null, pronunciation.LanguageId);
        foreach (var relation in lexeme.LexicalRelations)
            targets[relation.Id] = new(Ref(relation.Id, "relation"), "lexical_relation",
                relation.Id, lexeme.Id, relation.SourceSenseId, relation.TargetLanguageId);
        var bindingsForRequest = targets.Values.Where(item => supplied.Contains(item.TargetRef))
            .OrderBy(item => item.CanonicalId).ThenBy(item => item.TargetKind, StringComparer.Ordinal).ToArray();
        if (bindingsForRequest.Length != supplied.Count)
            throw new DictionaryAiProviderException("invalid_references");
        var siblings = await IdentitySiblingsAsync(db, lexeme.WordId, lexeme.PartOfSpeechId, lexeme.EntryKind, token);
        var snapshot = JsonSerializer.Serialize(new
        {
            schemaVersion = DictionaryCorrectionContract.BaseVersion,
            owner = new { wordId = lexeme.WordId, lexemeId = lexeme.Id, languageId = lexeme.Word.LanguageId,
                lexeme.PartOfSpeechId, lemma = lexeme.Word.Text, partOfSpeechCode = "verb",
                entryKind = Kind(lexeme.EntryKind), lexeme.LexemeKey, lexicalIdentity = ReadIdentity(lexeme) },
            referenceLanguageId = reference,
            profileVersion = work.Scope.CompletenessProfileVersion,
            operationKind = JsonNamingPolicy.SnakeCaseLower.ConvertName(CorrectionOperation(work.Request).ToString()),
            context,
            targetBindings = bindingsForRequest,
            componentRevisions = lexeme.ComponentStates.OrderBy(item => item.Id).Select(item => new
            {
                componentStateId = item.Id, componentType = JsonNamingPolicy.SnakeCaseLower.ConvertName(item.ComponentType.ToString()),
                ownerLexemeId = item.WordLexemeId, senseId = item.WordSenseId, item.ReferenceLanguageId,
                item.ContentRevision, reviewRevision = item.ReviewedRevision
            }),
            identityContext = siblings.Select(item => new { item.Id, item.WordId, item.PartOfSpeechId,
                entryKind = Kind(item.EntryKind), item.LexemeKey, lexicalIdentity = ReadIdentity(item) })
        }, Json);
        await RequireCorrectionJsonSizeAsync(db, snapshot, DictionaryCorrectionContract.MaximumBaseBytes, token);
        return snapshot;
    }

    private JsonElement CorrectionContext(object request) => request switch
    {
        DictionarySenseDetailsV2Request value => LazyCorrectionContext(value.ExistingData,value.ExistingData.Senses.Single().Reference,null),
        DictionarySenseDetailsRequest value => LazyCorrectionContext(value.ExistingData,value.ExistingData.Senses.Single().Reference,null),
        DictionaryVerbGrammarSectionRequest value => LazyCorrectionContext(value.ExistingData,
            value.ExistingData.Lexeme.Senses.SingleOrDefault()?.Reference,value.Selector),
        DictionaryAiIdentityStageRequest value => value.ExistingData,
        DictionaryAiSenseInventoryRequest value => JsonSerializer.SerializeToElement(value.ExistingData, Json),
        DictionaryAiTranslationCompletionRequest value => JsonSerializer.SerializeToElement(value.ExistingData, Json),
        DictionaryAiGrammarRequest value => JsonSerializer.SerializeToElement(value.ExistingData, Json),
        DictionaryAiLexicalRelationsRequest value => JsonSerializer.SerializeToElement(value.ExistingData, Json),
        DictionaryAiPronunciationRequest value => JsonSerializer.SerializeToElement(value.ExistingData, Json),
        DictionaryCoreCoverageRequest value => JsonSerializer.SerializeToElement(value.ExistingData, Json),
        _ => throw new DictionaryAiProviderException("unsupported_stage")
    };

    private JsonElement LazyCorrectionContext(object context,string? senseRef,DictionaryGrammarSelector? selector)
    {
        var node=JsonSerializer.SerializeToNode(context,context.GetType(),Json)!.AsObject();
        node["_focusSenseId"]=senseRef is null?null:JsonValue.Create(Id(senseRef));
        node["_selector"]=JsonSerializer.SerializeToNode(selector,Json);
        return JsonSerializer.SerializeToElement(node,Json);
    }

    private static DictionaryCorrectionOperationKind CorrectionOperation(object request)
    {
        if (request is DictionaryAiIdentityStageRequest identity) request = identity.LegacyRequest;
        return request switch
        {
            DictionaryAiSenseInventoryRequest => DictionaryCorrectionOperationKind.SenseInventory,
            DictionaryAiTranslationCompletionRequest => DictionaryCorrectionOperationKind.TranslationCompletion,
            DictionaryVerbGrammarSectionRequest => DictionaryCorrectionOperationKind.GrammarMorphology,
            DictionarySenseDetailsV2Request => DictionaryCorrectionOperationKind.LexicalRelations,
            DictionarySenseDetailsRequest => DictionaryCorrectionOperationKind.LexicalRelations,
            DictionaryAiGrammarRequest => DictionaryCorrectionOperationKind.GrammarMorphology,
            DictionaryAiLexicalRelationsRequest => DictionaryCorrectionOperationKind.LexicalRelations,
            DictionaryAiPronunciationRequest => DictionaryCorrectionOperationKind.Pronunciation,
            DictionaryCoreCoverageRequest => DictionaryCorrectionOperationKind.CoreCoverage,
            _ => throw new DictionaryAiProviderException("unsupported_stage")
        };
    }

    private static async Task RequireCorrectionJsonSizeAsync(
        LexiLoopDbContext db, string value, int maximum, CancellationToken token)
    {
        if (Encoding.UTF8.GetByteCount(value) > maximum)
            throw new DictionaryAiProviderException("correction_capture_limit");
        var postgresBytes = await db.Database.SqlQuery<int>(
            $"SELECT octet_length(CAST({value} AS jsonb)::text) AS \"Value\"").SingleAsync(token);
        if (postgresBytes > maximum) throw new DictionaryAiProviderException("correction_capture_limit");
    }

    private static readonly HashSet<string> CorrectionReferenceProperties =
        ["reference", "lexemeRef", "senseRef", "formRef", "targetRef"];

    private static void CollectCorrectionReferences(JsonElement value, HashSet<string> referencesInContext)
    {
        if (value.ValueKind == JsonValueKind.Object)
            foreach (var property in value.EnumerateObject())
            {
                if (CorrectionReferenceProperties.Contains(property.Name) && property.Value.ValueKind == JsonValueKind.String)
                    referencesInContext.Add(property.Value.GetString()!);
                else CollectCorrectionReferences(property.Value, referencesInContext);
            }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var child in value.EnumerateArray()) CollectCorrectionReferences(child, referencesInContext);
    }

    private static Dictionary<string, string> CorrectionReferenceMap(string snapshot)
    {
        using var document = JsonDocument.Parse(snapshot);
        return document.RootElement.GetProperty("targetBindings").EnumerateArray().ToDictionary(
            item => item.GetProperty("targetRef").GetString()!,
            item => item.GetProperty("targetKind").GetString() + "_" + item.GetProperty("canonicalId").GetGuid().ToString("N"),
            StringComparer.Ordinal);
    }

    private static JsonNode NormalizeCorrectionJson(string value, string snapshot, bool payload)
    {
        var map = CorrectionReferenceMap(snapshot);
        var node = JsonNode.Parse(value)!;
        void Rewrite(JsonNode? current)
        {
            if (current is JsonObject objectNode)
                foreach (var property in objectNode.ToArray())
                {
                    if (property.Key == "affectedRefs" && property.Value is JsonArray affected)
                    {
                        for (var index = 0; index < affected.Count; index++)
                            if (affected[index] is JsonValue value && value.TryGetValue<string>(out var target)
                                && map.TryGetValue(target, out var bound)) affected[index] = bound;
                    }
                    else if (CorrectionReferenceProperties.Contains(property.Key) && property.Value is JsonValue scalar
                        && scalar.TryGetValue<string>(out var reference) && map.TryGetValue(reference, out var identity))
                        objectNode[property.Key] = identity;
                    else Rewrite(property.Value);
                }
            else if (current is JsonArray array)
                foreach (var child in array) Rewrite(child);
        }
        Rewrite(node);
        if (payload && node["schemaVersion"]?.GetValue<string>() == DictionaryUncertaintyReviewContract.Version)
        {
            foreach (var name in new[] { "affectedRefs", "missingEvidence" })
                node["failureDetails"]![name] = new JsonArray(node["failureDetails"]![name]!.AsArray()
                    .Select(item => item!.GetValue<string>()).Order(StringComparer.Ordinal)
                    .Select(item => JsonValue.Create(item) as JsonNode).ToArray());
        }
        else if (payload)
        {
            var suggestions = node["suggestions"]!.AsArray().OrderBy(item => item!["targetRef"]!.GetValue<string>(), StringComparer.Ordinal)
                .ThenBy(item => item!["reasonCode"]!.GetValue<string>(), StringComparer.Ordinal)
                .ThenBy(item => item!["proposedLanguage"]?.GetValue<string>(), StringComparer.Ordinal)
                .ThenBy(item => item!["proposedText"]?.GetValue<string>(), StringComparer.Ordinal)
                .Select(item => item!.DeepClone()).ToArray();
            node["suggestions"] = new JsonArray(suggestions);
        }
        return node;
    }

    private static bool SameCorrectionBase(string first, string second) =>
        JsonNode.DeepEquals(NormalizeCorrectionJson(first, first, false), NormalizeCorrectionJson(second, second, false));

    private static bool SameCorrectionPayload(string first, string firstBase, string second, string secondBase) =>
        JsonNode.DeepEquals(NormalizeCorrectionJson(first, firstBase, true), NormalizeCorrectionJson(second, secondBase, true));

    private sealed record CorrectionTarget(string TargetRef, string TargetKind, Guid CanonicalId,
        Guid OwnerLexemeId, Guid? SenseId, Guid? LanguageId);
    private sealed record CapturedCorrection(Guid WorkItemId, string Payload,
        DictionaryCorrectionProvenance Provenance, DictionaryCorrectionCaptureResult Result);
}
