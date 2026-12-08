using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public sealed class WordSenseDefinition : BaseEntity
{
    private WordSenseDefinition() { }

    internal WordSenseDefinition(WordSense sense, Guid languageId, string text, Guid? sourceId, string? sourceUrl)
    {
        ArgumentNullException.ThrowIfNull(sense);
        var normalized = DictionaryText.Identity(text, nameof(text));
        if (normalized.Length > 512 || normalized.Any(char.IsControl))
            throw new ArgumentException("Sense definitions must contain at most 512 characters without controls.", nameof(text));
        Sense = sense;
        WordSenseId = DomainGuard.RequireId(sense.Id, nameof(sense));
        LanguageId = DomainGuard.RequireId(languageId, nameof(languageId));
        DefinitionText = NormalizedDefinitionText = normalized;
        SourceId = sourceId.HasValue ? DomainGuard.RequireId(sourceId.Value, nameof(sourceId)) : null;
        SourceUrl = DictionaryText.Optional(sourceUrl);
        CreatedAtUtc = UpdatedAtUtc = DomainGuard.UtcNow();
    }

    public Guid WordSenseId { get; private set; }
    public Guid LanguageId { get; private set; }
    public string DefinitionText { get; private set; } = null!;
    public string NormalizedDefinitionText { get; private set; } = null!;
    public Guid? SourceId { get; private set; }
    public string? SourceUrl { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public WordSense Sense { get; private set; } = null!;
}
