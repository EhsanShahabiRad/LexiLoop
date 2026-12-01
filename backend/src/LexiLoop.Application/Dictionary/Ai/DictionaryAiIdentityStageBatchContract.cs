namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiIdentityStageBatch(
    DictionaryAiIdentityQueryRequest? QueryRequest,
    DictionaryAiIdentityQueryResult? QueryResult,
    DictionaryAiIdentityCandidate? SelectedCandidate,
    DictionaryAiIdentityStageRequest SenseRequest,
    DictionaryAiSenseInventoryResult SenseResult,
    DictionaryAiIdentityStageRequest TranslationRequest,
    DictionaryAiTranslationCompletionResult TranslationResult,
    DictionaryAiIdentityStageRequest GrammarRequest,
    DictionaryAiGrammarResult GrammarResult,
    DictionaryAiIdentityStageRequest RelationsRequest,
    DictionaryAiLexicalRelationsResult RelationsResult,
    DictionaryAiIdentityStageRequest PronunciationRequest,
    DictionaryAiPronunciationResult PronunciationResult);

public sealed class DictionaryAiIdentityStageBatchContract
{
    private readonly DictionaryAiIdentityContract contract = new();

    public void Validate(DictionaryAiIdentityStageBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var stages = new (DictionaryAiIdentityStageRequest Request, object Result)[]
        {
            (batch.SenseRequest, batch.SenseResult), (batch.TranslationRequest, batch.TranslationResult),
            (batch.GrammarRequest, batch.GrammarResult), (batch.RelationsRequest, batch.RelationsResult),
            (batch.PronunciationRequest, batch.PronunciationResult)
        };
        var origin = batch.SenseRequest;
        foreach (var stage in stages)
        {
            contract.ValidateResult(stage.Request, stage.Result);
            if (stage.Request.LexicalIdentity != origin.LexicalIdentity
                || stage.Request.LexemeRef != origin.LexemeRef
                || stage.Request.QueryText != origin.QueryText || stage.Request.QueryLanguage != origin.QueryLanguage
                || stage.Request.LearningLanguage != origin.LearningLanguage
                || stage.Request.ReferenceLanguage != origin.ReferenceLanguage
                || stage.Request.CompletenessProfileVersion != origin.CompletenessProfileVersion)
                throw new DictionaryAiContractException("invalid_handoff");
        }
        if ((batch.QueryRequest is null) != (batch.QueryResult is null))
            throw new DictionaryAiContractException("invalid_handoff");
        if (batch.QueryRequest is not null)
        {
            contract.ValidateResult(batch.QueryRequest, batch.QueryResult!);
            var candidate = batch.SelectedCandidate;
            var owner = batch.SenseRequest.LegacyRequest as DictionaryAiSenseInventoryRequest;
            if (candidate is null || owner is null || batch.QueryResult!.Status != "completed"
                || !batch.QueryResult.Data!.Candidates.Contains(candidate)
                || candidate.LexicalIdentity != origin.LexicalIdentity
                || candidate.Lemma != owner.ExistingData.Lemma
                || candidate.PartOfSpeechCode != owner.ExistingData.PartOfSpeechCode
                || candidate.EntryKind != owner.ExistingData.EntryKind
                || candidate.ExistingLexemeRef is not null && candidate.ExistingLexemeRef != origin.LexemeRef
                || batch.QueryRequest.QueryText != origin.QueryText
                || batch.QueryRequest.QueryLanguage != origin.QueryLanguage
                || batch.QueryRequest.LearningLanguage != origin.LearningLanguage
                || batch.QueryRequest.ReferenceLanguage != origin.ReferenceLanguage
                || batch.QueryRequest.CompletenessProfileVersion != origin.CompletenessProfileVersion)
                throw new DictionaryAiContractException("invalid_handoff");
        }
        var limits = new DictionaryAiComponentLimits(4096, 64, 256, 32, 128, 8, 8, 16, 262144);
        string[] languages = ["de", "en"];
        string[] parts = ["verb"];
        var legacy = new DictionaryAiStageBatchContract(
            new(new(256, 256, 16, 32768), languages, parts),
            new(new(4096, 64, 8, 256, 262144), languages, parts),
            new(limits, languages, parts), new(limits, languages, parts),
            new(limits, 256, "abcdefghijklmnopqrstuvwxyzæçðøħŋœɑɐɒɔəɛɜɡɣɦɪɫɲɹɾʀʁʃʊʋʌʎʒʔʕ", languages, parts));
        legacy.Validate(new(null, null,
            Require<DictionaryAiSenseInventoryRequest>(batch.SenseRequest.LegacyRequest),
            (DictionaryAiSenseInventoryResult)DictionaryAiIdentityContract.SemanticResult(batch.SenseResult),
            Require<DictionaryAiTranslationCompletionRequest>(batch.TranslationRequest.LegacyRequest),
            (DictionaryAiTranslationCompletionResult)DictionaryAiIdentityContract.SemanticResult(batch.TranslationResult),
            Require<DictionaryAiGrammarRequest>(batch.GrammarRequest.LegacyRequest),
            (DictionaryAiGrammarResult)DictionaryAiIdentityContract.SemanticResult(batch.GrammarResult),
            Require<DictionaryAiLexicalRelationsRequest>(batch.RelationsRequest.LegacyRequest),
            (DictionaryAiLexicalRelationsResult)DictionaryAiIdentityContract.SemanticResult(batch.RelationsResult),
            PronunciationHandoffView(batch),
            (DictionaryAiPronunciationResult)DictionaryAiIdentityContract.SemanticResult(batch.PronunciationResult)));
    }

    private static DictionaryAiPronunciationRequest PronunciationHandoffView(DictionaryAiIdentityStageBatch batch)
    {
        var request = Require<DictionaryAiPronunciationRequest>(batch.PronunciationRequest.LegacyRequest);
        var senses = request.ExistingData.Lexeme.Senses;
        if (!senses.All(sense => sense.DefinitionText is null && sense.DefinitionLanguage is null
            && sense.UsageNote is null && sense.RegisterLabel is null && sense.DomainLabel is null)) return request;
        var expected = Require<DictionaryAiTranslationCompletionRequest>(batch.TranslationRequest.LegacyRequest).ExistingData.Senses;
        if (senses.Count != expected.Count
            || !senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal)
                .SetEquals(expected.Select(sense => sense.Reference)))
            throw new DictionaryAiContractException("invalid_handoff");
        // Pronunciation carries owned references only. Restore semantic evidence solely for legacy handoff validation.
        return request with { ExistingData = request.ExistingData with { Lexeme = request.ExistingData.Lexeme with
        {
            Senses = expected.Select(sense => new DictionaryAiComponentSense(sense.Reference,
                sense.DefinitionText, sense.DefinitionLanguage, sense.UsageNote, sense.RegisterLabel, sense.DomainLabel)).ToArray()
        } } };
    }

    private static T Require<T>(object value) where T : class =>
        value as T ?? throw new DictionaryAiContractException("invalid_handoff");
}

