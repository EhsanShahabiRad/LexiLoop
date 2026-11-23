namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiStageBatch(
    DictionaryAiQueryResolutionRequest? QueryRequest,
    DictionaryAiQueryResolutionResult? QueryResult,
    DictionaryAiSenseInventoryRequest SenseRequest,
    DictionaryAiSenseInventoryResult SenseResult,
    DictionaryAiTranslationCompletionRequest TranslationRequest,
    DictionaryAiTranslationCompletionResult TranslationResult,
    DictionaryAiGrammarRequest GrammarRequest,
    DictionaryAiGrammarResult GrammarResult,
    DictionaryAiLexicalRelationsRequest RelationsRequest,
    DictionaryAiLexicalRelationsResult RelationsResult,
    DictionaryAiPronunciationRequest PronunciationRequest,
    DictionaryAiPronunciationResult PronunciationResult);

public sealed class DictionaryAiStageBatchContract(
    DictionaryAiQueryResolutionContract queryContract,
    DictionaryAiEnrichmentContract enrichmentContract,
    DictionaryAiGrammarContract grammarContract,
    DictionaryAiLexicalRelationsContract relationsContract,
    DictionaryAiPronunciationContract pronunciationContract)
{
    public void Validate(DictionaryAiStageBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        enrichmentContract.ValidateResult(batch.SenseRequest, batch.SenseResult);
        enrichmentContract.ValidateResult(batch.TranslationRequest, batch.TranslationResult);
        grammarContract.ValidateResult(batch.GrammarRequest, batch.GrammarResult);
        relationsContract.ValidateResult(batch.RelationsRequest, batch.RelationsResult);
        pronunciationContract.ValidateResult(batch.PronunciationRequest, batch.PronunciationResult);
        if (batch.SenseResult.Status != "completed" || batch.TranslationResult.Status != "completed"
            || batch.GrammarResult.Status != "completed" || batch.RelationsResult.Status != "completed"
            || batch.PronunciationResult.Status != "completed")
        {
            throw Reject();
        }

        var origin = batch.SenseRequest;
        ValidateRoles(origin, batch.TranslationRequest.QueryText, batch.TranslationRequest.QueryLanguage,
            batch.TranslationRequest.LearningLanguage, batch.TranslationRequest.ReferenceLanguage,
            batch.TranslationRequest.CompletenessProfileVersion);
        ValidateRoles(origin, batch.GrammarRequest.QueryText, batch.GrammarRequest.QueryLanguage,
            batch.GrammarRequest.LearningLanguage, batch.GrammarRequest.ReferenceLanguage,
            batch.GrammarRequest.CompletenessProfileVersion);
        ValidateRoles(origin, batch.RelationsRequest.QueryText, batch.RelationsRequest.QueryLanguage,
            batch.RelationsRequest.LearningLanguage, batch.RelationsRequest.ReferenceLanguage,
            batch.RelationsRequest.CompletenessProfileVersion);
        ValidateRoles(origin, batch.PronunciationRequest.QueryText, batch.PronunciationRequest.QueryLanguage,
            batch.PronunciationRequest.LearningLanguage, batch.PronunciationRequest.ReferenceLanguage,
            batch.PronunciationRequest.CompletenessProfileVersion);

        ValidateQuery(batch);
        ValidateSenseHandoff(batch);
        ValidateComponentContext(batch.TranslationRequest.ExistingData, batch.GrammarRequest.ExistingData.Lexeme);
        ValidateComponentContext(batch.TranslationRequest.ExistingData, batch.RelationsRequest.ExistingData.Lexeme);
        ValidateComponentContext(batch.TranslationRequest.ExistingData, batch.PronunciationRequest.ExistingData.Lexeme);
        ValidateFormHandoff(batch);
    }

    private void ValidateQuery(DictionaryAiStageBatch batch)
    {
        if ((batch.QueryRequest is null) != (batch.QueryResult is null))
        {
            throw Reject();
        }

        if (batch.QueryRequest is null)
        {
            return;
        }

        queryContract.ValidateResult(batch.QueryRequest, batch.QueryResult!);
        var origin = batch.SenseRequest;
        ValidateRoles(origin, batch.QueryRequest.QueryText, batch.QueryRequest.QueryLanguage,
            batch.QueryRequest.LearningLanguage, batch.QueryRequest.ReferenceLanguage,
            batch.QueryRequest.CompletenessProfileVersion);
        var lexeme = origin.ExistingData;
        if (batch.QueryResult!.Status != "completed" || batch.QueryResult.Data is null
            || !batch.QueryResult.Data.Candidates.Any(candidate =>
                Identity(candidate.Lemma) == Identity(lexeme.Lemma)
                && candidate.PartOfSpeechCode == lexeme.PartOfSpeechCode && candidate.EntryKind == lexeme.EntryKind))
        {
            throw Reject();
        }
    }

    private static void ValidateSenseHandoff(DictionaryAiStageBatch batch)
    {
        var before = batch.SenseRequest.ExistingData;
        var after = batch.TranslationRequest.ExistingData;
        if (!SameLexeme(before, after.LexemeRef, after.Lemma, after.PartOfSpeechCode, after.EntryKind))
        {
            throw Reject();
        }

        var afterSenses = after.Senses.ToDictionary(sense => sense.Reference, StringComparer.Ordinal);
        foreach (var sense in before.Senses)
        {
            if (!afterSenses.TryGetValue(sense.Reference, out var current)
                || !SameSense(sense, current)
                || sense.Translations.Count != current.Translations.Count
                || sense.Translations.Any(translation => !current.Translations.Contains(translation)))
            {
                throw Reject();
            }
        }

        var oldRefs = before.Senses.Select(sense => sense.Reference).ToHashSet(StringComparer.Ordinal);
        var added = after.Senses.Where(sense => !oldRefs.Contains(sense.Reference)).ToArray();
        var additions = batch.SenseResult.Data!.NewSenses;
        if (added.Length != additions.Count || added.Any(sense => sense.Translations.Count != 0)
            || additions.Any(addition => !added.Any(sense =>
                SameText(addition.DefinitionText, sense.DefinitionText)
                && addition.DefinitionLanguage == sense.DefinitionLanguage
                && SameText(addition.UsageNote, sense.UsageNote)
                && SameText(addition.RegisterLabel, sense.RegisterLabel)
                && SameText(addition.DomainLabel, sense.DomainLabel))))
        {
            throw Reject();
        }
    }

    private static void ValidateComponentContext(
        DictionaryAiEnrichmentContext expected,
        DictionaryAiComponentContext actual)
    {
        if (!SameLexeme(expected, actual.LexemeRef, actual.Lemma, actual.PartOfSpeechCode, actual.EntryKind)
            || expected.Senses.Count != actual.Senses.Count
            || expected.Senses.Any(sense => !actual.Senses.Any(current =>
                sense.Reference == current.Reference
                && SameText(sense.DefinitionText, current.DefinitionText)
                && sense.DefinitionLanguage == current.DefinitionLanguage
                && SameText(sense.UsageNote, current.UsageNote)
                && SameText(sense.RegisterLabel, current.RegisterLabel)
                && SameText(sense.DomainLabel, current.DomainLabel))))
        {
            throw Reject();
        }
    }

    private static void ValidateFormHandoff(DictionaryAiStageBatch batch)
    {
        var before = batch.GrammarRequest.ExistingData.Forms;
        var after = batch.PronunciationRequest.ExistingData.Forms;
        foreach (var form in before)
        {
            if (!after.Any(current => current.Reference == form.Reference
                && SameText(current.FormText, form.Form.FormText)))
            {
                throw Reject();
            }
        }

        var oldRefs = before.Select(form => form.Reference).ToHashSet(StringComparer.Ordinal);
        var added = after.Where(form => !oldRefs.Contains(form.Reference)).ToArray();
        var additions = batch.GrammarResult.Data!.AtomicForms;
        var reserved = batch.GrammarRequest.ExistingData.GrammarProfiles.Select(profile => profile.Reference)
            .Concat(batch.TranslationRequest.ExistingData.Senses.SelectMany(sense =>
                sense.Translations.Select(translation => translation.Reference))).ToHashSet(StringComparer.Ordinal);
        if (added.Length != additions.Count || added.Any(form => reserved.Contains(form.Reference))
            || !added.Select(form => Identity(form.FormText)).Order(StringComparer.Ordinal)
                .SequenceEqual(additions.Select(form => Identity(form.FormText)).Order(StringComparer.Ordinal)))
        {
            throw Reject();
        }
    }

    private static void ValidateRoles(
        DictionaryAiSenseInventoryRequest expected,
        string text,
        string queryLanguage,
        string learningLanguage,
        string referenceLanguage,
        string profile)
    {
        if (!SameText(expected.QueryText, text) || expected.QueryLanguage != queryLanguage
            || expected.LearningLanguage != learningLanguage || expected.ReferenceLanguage != referenceLanguage
            || expected.CompletenessProfileVersion != profile)
        {
            throw Reject();
        }
    }

    private static bool SameLexeme(
        DictionaryAiEnrichmentContext expected, string reference, string lemma, string partOfSpeech, string kind) =>
        expected.LexemeRef == reference && SameText(expected.Lemma, lemma)
        && expected.PartOfSpeechCode == partOfSpeech && expected.EntryKind == kind;

    private static bool SameSense(DictionaryAiSenseContext expected, DictionaryAiSenseContext actual) =>
        SameText(expected.DefinitionText, actual.DefinitionText) && expected.DefinitionLanguage == actual.DefinitionLanguage
        && SameText(expected.UsageNote, actual.UsageNote) && SameText(expected.RegisterLabel, actual.RegisterLabel)
        && SameText(expected.DomainLabel, actual.DomainLabel);

    private static bool SameText(string? expected, string? actual) =>
        expected is null ? actual is null : actual is not null && Identity(expected) == Identity(actual);

    private static string Identity(string value) => DictionaryAiComponentContractGuard.Identity(value);

    private static DictionaryAiContractException Reject() => new("invalid_stage_handoff");
}
