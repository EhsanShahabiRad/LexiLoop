namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiPronunciationRequest(
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string CompletenessProfileVersion,
    DictionaryAiPronunciationContext ExistingData)
{
    public string SchemaVersion => DictionaryAiPronunciationContract.SchemaVersion;

    public string Stage => "pronunciation";
}

public sealed record DictionaryAiPronunciationContext(
    DictionaryAiComponentContext Lexeme,
    IReadOnlyList<DictionaryAiPronunciationFormContext> Forms,
    IReadOnlyList<DictionaryAiExistingPronunciation> Pronunciations);

public sealed record DictionaryAiPronunciationFormContext(string Reference, string FormText);

public sealed record DictionaryAiExistingPronunciation(
    string Reference,
    string? FormRef,
    string Text,
    string Language,
    string? Ipa,
    string? Accent,
    string? Region);

public sealed record DictionaryAiNewPronunciation(
    string? FormRef,
    string Text,
    string Language,
    string Ipa,
    string? Accent,
    string? Region,
    string? MaterialDifferenceNote);

public sealed record DictionaryAiPronunciationResult(
    string SchemaVersion,
    string Stage,
    string Status,
    DictionaryAiPronunciationData? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals,
    string? ReasonCode);

public sealed record DictionaryAiPronunciationData(
    IReadOnlyList<string> AcceptedPronunciationRefs,
    IReadOnlyList<DictionaryAiNewPronunciation> NewPronunciations);

public interface IDictionaryAiPronunciationProvider
{
    Task<DictionaryAiPronunciationResult> EnrichAsync(
        DictionaryAiPronunciationRequest request,
        CancellationToken cancellationToken = default);
}
