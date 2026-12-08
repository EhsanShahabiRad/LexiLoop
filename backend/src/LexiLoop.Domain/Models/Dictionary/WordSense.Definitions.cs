namespace LexiLoop.Domain.Models.Dictionary;

public partial class WordSense
{
    private readonly List<WordSenseDefinition> _definitions = [];
    public IReadOnlyCollection<WordSenseDefinition> Definitions => _definitions.AsReadOnly();

    public WordSenseDefinition AddDefinition(Guid languageId, string text, Guid? sourceId = null, string? sourceUrl = null)
    {
        if (_definitions.Any(d => d.LanguageId == languageId))
            throw new InvalidOperationException("A definition already exists for this sense and language.");
        var definition = new WordSenseDefinition(this, languageId, text, sourceId, sourceUrl);
        _definitions.Add(definition);
        return definition;
    }
}
