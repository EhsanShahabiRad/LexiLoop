namespace LexiLoop.Application.Dictionary;

public sealed record WordFormDto(
    Guid Id,
    string FormType,
    string FormText,
    string NormalizedForm,
    Guid? PartOfSpeechId,
    string? Tense,
    string? Mood,
    string? GrammaticalPerson,
    string? GrammaticalNumber,
    string? GrammaticalCase,
    string? Gender,
    string? Note,
    int SortOrder);
