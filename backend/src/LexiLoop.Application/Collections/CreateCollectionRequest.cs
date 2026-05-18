namespace LexiLoop.Application.Collections;

public sealed record CreateCollectionRequest(
    Guid LanguagePairId,
    string Name,
    string? Color = null,
    IReadOnlyList<string>? Tags = null);
