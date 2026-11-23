namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiLexicalRelationsRequest(
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string CompletenessProfileVersion,
    DictionaryAiLexicalRelationsContext ExistingData)
{
    public string SchemaVersion => DictionaryAiLexicalRelationsContract.SchemaVersion;

    public string Stage => "lexical_relations";
}

public sealed record DictionaryAiLexicalRelationsContext(
    DictionaryAiComponentContext Lexeme,
    IReadOnlyList<DictionaryAiExistingRelation> Relations);

public sealed record DictionaryAiExistingRelation(
    string Reference,
    string SenseRef,
    string RelationType,
    DictionaryAiRelationTarget Target);

public sealed record DictionaryAiRelationTarget(
    string TargetText,
    string TargetLanguage,
    string? UsageNote,
    string? RegisterLabel);

public sealed record DictionaryAiLexicalRelationsResult(
    string SchemaVersion,
    string Stage,
    string Status,
    DictionaryAiLexicalRelationsData? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals,
    string? ReasonCode);

public sealed record DictionaryAiLexicalRelationsData(
    IReadOnlyList<DictionaryAiRelationAssessment> Assessments);

public sealed record DictionaryAiRelationAssessment(
    string SenseRef,
    string RelationType,
    string AssessmentStatus,
    IReadOnlyList<string> AcceptedRelationRefs,
    IReadOnlyList<DictionaryAiRelationTarget> Additions);

public interface IDictionaryAiLexicalRelationsProvider
{
    Task<DictionaryAiLexicalRelationsResult> EnrichAsync(
        DictionaryAiLexicalRelationsRequest request,
        CancellationToken cancellationToken = default);
}
