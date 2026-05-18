using LexiLoop.Domain.Models.Collections;

namespace LexiLoop.Application.Collections;

public sealed record CollectionDto(
    Guid Id,
    Guid LanguagePairId,
    string Name,
    CollectionKind Kind,
    string? Color,
    bool IsSystem,
    IReadOnlyList<string> Tags,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);
