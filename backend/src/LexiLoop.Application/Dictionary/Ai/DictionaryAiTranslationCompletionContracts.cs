namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiTranslationCompletionRequest(
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string CompletenessProfileVersion,
    DictionaryAiEnrichmentContext ExistingData)
{
    public string SchemaVersion => DictionaryAiEnrichmentContract.TranslationCompletionSchemaVersion;

    public string Stage => "translation_completion";
}

public sealed record DictionaryAiTranslationCompletionResult(
    string SchemaVersion,
    string Stage,
    string Status,
    DictionaryAiTranslationCompletionData? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals,
    string? ReasonCode);

public sealed record DictionaryAiTranslationCompletionData(
    IReadOnlyList<string> AcceptedTranslationRefs,
    IReadOnlyList<DictionaryAiNewTranslation> NewTranslations);

public sealed record DictionaryAiNewTranslation(
    string SenseRef,
    string TranslationText,
    string TranslationLanguage,
    string? UsageNote,
    string? RegisterLabel,
    DictionaryAiTargetLookup? TargetLookup);

public sealed record DictionaryAiTargetLookup(
    string Lemma,
    string? PartOfSpeechCode,
    string? EntryKind,
    IReadOnlyList<DictionaryAiLookupForm> Forms);

public sealed record DictionaryAiLookupForm(
    string FormText,
    string FormType);

public interface IDictionaryAiTranslationCompletionProvider
{
    Task<DictionaryAiTranslationCompletionResult> CompleteAsync(
        DictionaryAiTranslationCompletionRequest request,
        CancellationToken cancellationToken = default);
}
