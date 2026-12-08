namespace LexiLoop.Application.Dictionary;

public sealed record WordSenseDto(
    Guid Id,
    string? DefinitionText,
    string? UsageNote,
    string? RegisterLabel,
    string? DomainLabel,
    int DisplayOrder,
    IReadOnlyList<SenseTranslationDto> Translations,
    IReadOnlyList<ExampleSentenceDto> Examples)
{
    public ReferenceDefinitionDto? ReferenceDefinition { get; init; }
    public string ReferenceDefinitionStatus { get; init; } = "missing";
}

public sealed record ReferenceDefinitionDto(string LanguageCode, string Text);
