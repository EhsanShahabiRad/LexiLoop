using System.Text.Json.Serialization;

namespace LexiLoop.Application.Dictionary;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DictionaryResolutionRequest(
    string Text,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage);

public sealed record DictionaryResolutionResultDto(
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string Status,
    IReadOnlyList<DictionaryResolutionMatchDto> Matches)
{
    public static DictionaryResolutionResultDto Empty(DictionaryResolutionRequest? request, string status) =>
        new(request?.Text ?? string.Empty, request?.QueryLanguage ?? string.Empty,
            request?.LearningLanguage ?? string.Empty, request?.ReferenceLanguage ?? string.Empty, status, []);
}

public sealed record DictionaryResolutionMatchDto(
    string MatchType,
    string MatchedText,
    IReadOnlyList<Guid> MatchedFormIds,
    DictionaryWordDto Word,
    DictionaryResolutionLexemeDto Lexeme);

public sealed record DictionaryResolutionLexemeDto(
    Guid Id,
    Guid? PartOfSpeechId,
    string? PartOfSpeechCode,
    string? PartOfSpeechName,
    string EntryKind,
    string? LexemeKey,
    int DisplayOrder,
    IReadOnlyList<WordSenseDto> Senses,
    IReadOnlyList<WordFormDto> Forms,
    IReadOnlyList<GrammarProfileDto> GrammarProfiles,
    IReadOnlyList<PronunciationDto> Pronunciations,
    IReadOnlyList<ExampleSentenceDto> Examples,
    IReadOnlyList<DictionaryLexicalRelationDto> LexicalRelations,
    IReadOnlyList<DictionaryComponentStateDto> ComponentStates);

public sealed record DictionaryLexicalRelationDto(
    Guid Id,
    Guid? WordSenseId,
    string RelationType,
    string TargetText,
    string TargetLanguage,
    Guid? TargetWordId,
    Guid? TargetWordLexemeId,
    Guid? TargetSenseId,
    string ResolutionStatus);

public sealed record DictionaryComponentStateDto(
    string ComponentType,
    Guid? WordSenseId,
    string? ReferenceLanguage,
    string CoverageStatus,
    string ReviewStatus,
    bool IsStale);

public sealed record DictionaryResolutionPolicy(int MaxQueryLength, string GermanVerbProfileVersion);

public sealed record DictionaryResolutionQuery(
    string Text,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string GermanVerbProfileVersion,
    DateTime UtcNow);

public interface IDictionaryResolutionStore
{
    Task<IReadOnlyList<DictionaryResolutionMatchDto>> FindAsync(
        DictionaryResolutionQuery query,
        CancellationToken cancellationToken = default);
}

public interface IDictionaryResolutionService
{
    Task<DictionaryResolutionResultDto> ResolveAsync(
        DictionaryResolutionRequest? request,
        CancellationToken cancellationToken = default);
}

public sealed class DictionaryResolutionUnavailableException()
    : Exception("Canonical dictionary resolution is temporarily unavailable.");
