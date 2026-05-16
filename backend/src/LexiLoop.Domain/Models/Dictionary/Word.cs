using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class Word : AggregateRoot
{
    private Word()
    {
        Text = string.Empty;
        NormalizedText = string.Empty;
    }

    public Word(string text, Guid languageId)
    {
        Text = DomainGuard.RequireText(text, nameof(text));
        NormalizedText = Normalize(Text);
        LanguageId = DomainGuard.RequireId(languageId, nameof(languageId));
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string Text { get; private set; }

    public string NormalizedText { get; private set; }

    public Guid LanguageId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void UpdateText(string text)
    {
        Text = DomainGuard.RequireText(text, nameof(text));
        NormalizedText = Normalize(Text);
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    public static string Normalize(string text)
    {
        return DomainGuard.RequireText(text, nameof(text)).ToLowerInvariant();
    }
}
