namespace LexiLoop.Application.Dictionary;

public sealed record GrammarProfileDto(
    Guid Id,
    Guid? PartOfSpeechId,
    string? Article,
    string? Gender,
    string? PluralForm,
    string? AuxiliaryVerb,
    string? ComparativeForm,
    string? SuperlativeForm,
    bool IsIrregular,
    string? GrammarNote);
