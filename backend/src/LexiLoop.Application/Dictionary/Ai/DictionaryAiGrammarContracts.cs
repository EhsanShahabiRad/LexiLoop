namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiGrammarRequest(
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string CompletenessProfileVersion,
    DictionaryAiGrammarContext ExistingData)
{
    public string SchemaVersion => DictionaryAiGrammarContract.SchemaVersion;

    public string Stage => "grammar_morphology";
}

public sealed record DictionaryAiGrammarContext(
    DictionaryAiComponentContext Lexeme,
    IReadOnlyList<DictionaryAiExistingForm> Forms,
    IReadOnlyList<DictionaryAiExistingGrammarProfile> GrammarProfiles);

public sealed record DictionaryAiExistingForm(string Reference, DictionaryAiAtomicForm Form);

public sealed record DictionaryAiExistingGrammarProfile(
    string Reference,
    string ProfileType,
    DictionaryAiGrammarProfile Data);

public sealed record DictionaryAiGrammarProfile(
    IReadOnlyList<DictionaryAiGrammarFeature> Classification,
    IReadOnlyList<DictionaryAiGrammarFeature> PrincipalParts,
    IReadOnlyList<DictionaryAiActiveParadigmSlot> ActiveParadigms,
    IReadOnlyList<DictionaryAiSenseValency> SenseValency);

public sealed record DictionaryAiGrammarFeature(
    string Key,
    string AssessmentStatus,
    IReadOnlyList<string> Values,
    string? Note);

public sealed record DictionaryAiAtomicForm(
    string FormText,
    string FormType,
    string? Mood,
    string? Tense,
    string? Person,
    string? Number);

public sealed record DictionaryAiActiveParadigmSlot(
    string Mood,
    string Tense,
    string Person,
    string? Number,
    string AssessmentStatus,
    IReadOnlyList<string> Forms,
    string? Note);

public sealed record DictionaryAiSenseValency(
    string SenseRef,
    string AssessmentStatus,
    string? Transitivity,
    IReadOnlyList<string> Auxiliaries,
    IReadOnlyList<DictionaryAiComplement> Complements,
    string? Note);

public sealed record DictionaryAiComplement(
    string Kind,
    string Requirement,
    string? Case,
    string? Preposition,
    string? Pattern);

public sealed record DictionaryAiGrammarResult(
    string SchemaVersion,
    string Stage,
    string Status,
    DictionaryAiGrammarData? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals,
    string? ReasonCode);

public sealed record DictionaryAiGrammarData(
    IReadOnlyList<string> AcceptedFormRefs,
    IReadOnlyList<string> AcceptedGrammarProfileRefs,
    IReadOnlyList<DictionaryAiAtomicForm> AtomicForms,
    DictionaryAiGrammarProfile Additions);

public interface IDictionaryAiGrammarProvider
{
    Task<DictionaryAiGrammarResult> EnrichAsync(
        DictionaryAiGrammarRequest request,
        CancellationToken cancellationToken = default);
}
