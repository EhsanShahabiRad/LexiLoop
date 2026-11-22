namespace LexiLoop.Application.Dictionary;

public sealed record WordFormDto(
    Guid Id,
    string FormType,
    string FormText,
    string NormalizedFormText,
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
