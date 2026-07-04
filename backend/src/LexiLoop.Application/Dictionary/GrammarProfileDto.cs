namespace LexiLoop.Application.Dictionary;

public sealed record GrammarProfileDto(
    Guid Id,
    Guid? SenseId,
    Guid? PartOfSpeechId,
    string? Article,
    string? GrammaticalGender,
    string? PluralForm,
    string? AuxiliaryVerb,
    bool? IsIrregular,
    bool? IsReflexive,
    bool? IsSeparable,
    string? Transitivity,
    string? ConjugationClass,
    string? Comparative,
    string? Superlative,
    string? Notes,
    string? FeaturesJson);
