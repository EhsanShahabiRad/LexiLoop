namespace LexiLoop.Application.Dictionary;

public sealed record GrammarProfileDto(
    Guid Id,
    string ProfileType,
    string? CoverageStatus,
    string? Article,
    string? GrammaticalGender,
    string? PrimaryAuxiliaryVerb,
    bool? IsIrregular,
    bool? IsReflexive,
    bool? IsSeparable,
    string? Transitivity,
    string? ConjugationClass,
    string? Notes,
    string? FeaturesJson);
