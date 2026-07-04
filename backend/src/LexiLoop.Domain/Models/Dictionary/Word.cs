using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class Word : AggregateRoot
{
    private readonly List<WordSense> _senses = [];
    private readonly List<WordForm> _forms = [];
    private readonly List<WordGrammarProfile> _grammarProfiles = [];
    private readonly List<Pronunciation> _pronunciations = [];

    private Word()
    {
        Text = string.Empty;
        NormalizedText = string.Empty;
        EntryKind = LexicalEntryKind.Word;
    }

    public Word(
        string text,
        Guid languageId,
        LexicalEntryKind entryKind = LexicalEntryKind.Word,
        string? sortText = null)
    {
        Text = DomainGuard.RequireText(text, nameof(text));
        NormalizedText = Normalize(Text);
        LanguageId = DomainGuard.RequireId(languageId, nameof(languageId));
        EntryKind = entryKind;
        SortText = NormalizeOptional(sortText);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string Text { get; private set; }

    public string NormalizedText { get; private set; }

    public Guid LanguageId { get; private set; }

    public LexicalEntryKind EntryKind { get; private set; }

    public string? SortText { get; private set; }

    public IReadOnlyCollection<WordSense> Senses => _senses.AsReadOnly();

    public IReadOnlyCollection<WordForm> Forms => _forms.AsReadOnly();

    public IReadOnlyCollection<WordGrammarProfile> GrammarProfiles => _grammarProfiles.AsReadOnly();

    public IReadOnlyCollection<Pronunciation> Pronunciations => _pronunciations.AsReadOnly();

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void UpdateText(string text, string? sortText = null)
    {
        Text = DomainGuard.RequireText(text, nameof(text));
        NormalizedText = Normalize(Text);
        SortText = NormalizeOptional(sortText);
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    public WordSense AddSense(
        Guid? partOfSpeechId = null,
        Guid? definitionLanguageId = null,
        string? definitionText = null,
        string? usageNote = null,
        string? registerLabel = null,
        string? domainLabel = null,
        string? senseKey = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceEntryId = null,
        string? sourceSenseId = null,
        string? sourceUrl = null)
    {
        var sense = new WordSense(
            this,
            partOfSpeechId,
            definitionLanguageId,
            definitionText,
            usageNote,
            registerLabel,
            domainLabel,
            senseKey,
            displayOrder,
            sourceId,
            importBatchId,
            sourceEntryId,
            sourceSenseId,
            sourceUrl);

        _senses.Add(sense);
        Touch();

        return sense;
    }

    public WordForm AddForm(
        string formType,
        string formText,
        WordSense? sense = null,
        Guid? partOfSpeechId = null,
        string? tense = null,
        string? mood = null,
        string? grammaticalPerson = null,
        string? grammaticalNumber = null,
        string? grammaticalGender = null,
        string? grammaticalCase = null,
        string? degree = null,
        string? grammarNote = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceFormId = null)
    {
        var form = new WordForm(
            this,
            sense,
            formType,
            formText,
            partOfSpeechId,
            tense,
            mood,
            grammaticalPerson,
            grammaticalNumber,
            grammaticalGender,
            grammaticalCase,
            degree,
            grammarNote,
            featuresJson,
            displayOrder,
            sourceId,
            importBatchId,
            sourceFormId);

        _forms.Add(form);
        Touch();

        return form;
    }

    public WordGrammarProfile AddGrammarProfile(
        WordSense? sense = null,
        Guid? partOfSpeechId = null,
        string? article = null,
        string? grammaticalGender = null,
        string? pluralForm = null,
        string? auxiliaryVerb = null,
        bool? isIrregular = null,
        bool? isReflexive = null,
        bool? isSeparable = null,
        string? transitivity = null,
        string? conjugationClass = null,
        string? comparative = null,
        string? superlative = null,
        string? notes = null,
        string? featuresJson = null,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourceProfileId = null)
    {
        var grammarProfile = new WordGrammarProfile(
            this,
            sense,
            partOfSpeechId,
            article,
            grammaticalGender,
            pluralForm,
            auxiliaryVerb,
            isIrregular,
            isReflexive,
            isSeparable,
            transitivity,
            conjugationClass,
            comparative,
            superlative,
            notes,
            featuresJson,
            sourceId,
            importBatchId,
            sourceProfileId);

        _grammarProfiles.Add(grammarProfile);
        Touch();

        return grammarProfile;
    }

    public Pronunciation AddPronunciation(
        string text,
        WordSense? sense = null,
        string? ipa = null,
        string? accent = null,
        string? region = null,
        string? audioUrl = null,
        string? audioFormat = null,
        Guid? audioAssetId = null,
        Guid? sourceId = null,
        Guid? importBatchId = null,
        string? sourcePronunciationId = null)
    {
        var pronunciation = new Pronunciation(
            this,
            text,
            sense,
            ipa,
            accent,
            region,
            audioUrl,
            audioFormat,
            audioAssetId,
            sourceId,
            importBatchId,
            sourcePronunciationId);

        _pronunciations.Add(pronunciation);
        Touch();

        return pronunciation;
    }

    public static string Normalize(string text)
    {
        return DomainGuard.RequireText(text, nameof(text)).ToLowerInvariant();
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
