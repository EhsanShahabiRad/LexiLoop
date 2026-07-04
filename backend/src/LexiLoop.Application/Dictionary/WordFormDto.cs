namespace LexiLoop.Application.Dictionary;

public sealed record WordFormDto(
    Guid Id,
    Guid? SenseId,
    string FormType,
    string FormText,
    string NormalizedFormText,
    Guid? PartOfSpeechId,
    string? Tense,
    string? Mood,
    string? GrammaticalPerson,
    string? GrammaticalNumber,
    string? GrammaticalGender,
    string? GrammaticalCase,
    string? Degree,
    string? GrammarNote,
    string? FeaturesJson,
    int DisplayOrder);
