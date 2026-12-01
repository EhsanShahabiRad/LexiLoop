using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class Pronunciation : BaseEntity
{
    private Pronunciation()
    {
        Text = string.Empty;
        NormalizedText = string.Empty;
    }

    public Pronunciation(
        WordLexeme wordLexeme,
        Guid languageId,
        string text,
        WordForm? wordForm = null,
        string? ipa = null,
        string? accent = null,
        string? region = null,
        string? audioUrl = null,
        string? audioFormat = null,
        string? featuresJson = null,
        Guid? sourceId = null)
    {
        ArgumentNullException.ThrowIfNull(wordLexeme);

        wordForm?.EnsureBelongsToLexeme(wordLexeme);

        WordLexeme = wordLexeme;
        WordLexemeId = DomainGuard.RequireId(wordLexeme.Id, nameof(wordLexeme));
        WordFormId = wordForm?.Id;
        LanguageId = DomainGuard.RequireId(languageId, nameof(languageId));
        Text = DictionaryText.Identity(text, nameof(text));
        NormalizedText = DictionaryText.Identity(Text, nameof(text));
        Ipa = DictionaryText.Optional(ipa);
        Accent = DictionaryText.Optional(accent);
        Region = DictionaryText.Optional(region);
        AudioUrl = DictionaryText.Optional(audioUrl);
        AudioFormat = DictionaryText.Optional(audioFormat);
        FeaturesJson = DictionaryText.Optional(featuresJson);
        SourceId = sourceId;
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordLexemeId { get; private set; }

    public Guid? WordFormId { get; private set; }

    public Guid LanguageId { get; private set; }

    public string Text { get; private set; }

    public string NormalizedText { get; private set; }

    public string? Ipa { get; private set; }

    public string? Accent { get; private set; }

    public string? Region { get; private set; }

    public string? AudioUrl { get; private set; }

    public string? AudioFormat { get; private set; }

    public string? FeaturesJson { get; private set; }

    public Guid? SourceId { get; private set; }

    public WordLexeme WordLexeme { get; private set; } = null!;

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static string Normalize(string text)
    {
        return DictionaryText.Identity(text, nameof(text));
    }
}
