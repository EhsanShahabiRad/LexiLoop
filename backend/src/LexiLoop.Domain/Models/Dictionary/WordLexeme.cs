using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class WordLexeme : AggregateRoot
{
    private readonly List<WordSense> _senses = [];
    private readonly List<WordForm> _forms = [];
    private readonly List<WordGrammarProfile> _grammarProfiles = [];
    private readonly List<ExampleSentence> _exampleSentences = [];
    private readonly List<Pronunciation> _pronunciations = [];
    private readonly List<LexicalRelation> _lexicalRelations = [];
    private readonly List<DictionaryComponentState> _componentStates = [];

    private WordLexeme()
    {
    }

    public WordLexeme(
        Word word,
        Guid? partOfSpeechId = null,
        LexicalEntryKind entryKind = LexicalEntryKind.Word,
        string? lexemeKey = null,
        string? coverageStatus = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        string? sourceUrl = null)
    {
        ArgumentNullException.ThrowIfNull(word);

        Word = word;
        WordId = DomainGuard.RequireId(word.Id, nameof(word));
        PartOfSpeechId = partOfSpeechId;
        EntryKind = entryKind;
        LexemeKey = DictionaryText.Optional(lexemeKey);
        CoverageStatus = DictionaryText.Optional(coverageStatus);
        FeaturesJson = DictionaryText.Optional(featuresJson);
        DisplayOrder = displayOrder;
        SourceId = sourceId;
        SourceUrl = DictionaryText.Optional(sourceUrl);
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid WordId { get; private set; }

    public Guid? PartOfSpeechId { get; private set; }

    public LexicalEntryKind EntryKind { get; private set; }

    public string? LexemeKey { get; private set; }

    public string? CoverageStatus { get; private set; }

    public string? FeaturesJson { get; private set; }

    public int DisplayOrder { get; private set; }

    public Guid? SourceId { get; private set; }

    public string? SourceUrl { get; private set; }

    public Word Word { get; private set; } = null!;

    public IReadOnlyCollection<WordSense> Senses => _senses.AsReadOnly();

    public IReadOnlyCollection<WordForm> Forms => _forms.AsReadOnly();

    public IReadOnlyCollection<WordGrammarProfile> GrammarProfiles => _grammarProfiles.AsReadOnly();

    public IReadOnlyCollection<ExampleSentence> ExampleSentences => _exampleSentences.AsReadOnly();

    public IReadOnlyCollection<Pronunciation> Pronunciations => _pronunciations.AsReadOnly();

    public IReadOnlyCollection<LexicalRelation> LexicalRelations => _lexicalRelations.AsReadOnly();

    public IReadOnlyCollection<DictionaryComponentState> ComponentStates => _componentStates.AsReadOnly();

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public void EnsureBelongsToWord(Word word)
    {
        ArgumentNullException.ThrowIfNull(word);

        if (WordId != word.Id)
        {
            throw new ArgumentException("Word lexeme must belong to the supplied word.", nameof(word));
        }
    }

    public WordSense AddSense(
        Guid? definitionLanguageId = null,
        string? definitionText = null,
        string? usageNote = null,
        string? registerLabel = null,
        string? domainLabel = null,
        string? senseKey = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null,
        string? sourceUrl = null)
    {
        var sense = new WordSense(
            this,
            definitionLanguageId,
            definitionText,
            usageNote,
            registerLabel,
            domainLabel,
            senseKey,
            featuresJson,
            displayOrder,
            sourceId,
            sourceUrl);

        _senses.Add(sense);
        Touch();
        return sense;
    }

    public WordForm AddForm(
        string formType,
        string formText,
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
        Guid? sourceId = null)
    {
        var form = new WordForm(
            this,
            formType,
            formText,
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
            sourceId);

        _forms.Add(form);
        Touch();
        return form;
    }

    public WordGrammarProfile AddGrammarProfile(
        string profileType,
        string? coverageStatus = null,
        string? article = null,
        string? grammaticalGender = null,
        string? primaryAuxiliaryVerb = null,
        bool? isIrregular = null,
        bool? isReflexive = null,
        bool? isSeparable = null,
        string? transitivity = null,
        string? conjugationClass = null,
        string? notes = null,
        string? featuresJson = null,
        Guid? sourceId = null)
    {
        var profile = new WordGrammarProfile(
            this,
            profileType,
            coverageStatus,
            article,
            grammaticalGender,
            primaryAuxiliaryVerb,
            isIrregular,
            isReflexive,
            isSeparable,
            transitivity,
            conjugationClass,
            notes,
            featuresJson,
            sourceId);

        _grammarProfiles.Add(profile);
        Touch();
        return profile;
    }

    public Pronunciation AddPronunciation(
        string text,
        Guid languageId,
        WordForm? wordForm = null,
        string? ipa = null,
        string? accent = null,
        string? region = null,
        string? audioUrl = null,
        string? audioFormat = null,
        string? featuresJson = null,
        Guid? sourceId = null)
    {
        var pronunciation = new Pronunciation(
            this,
            languageId,
            text,
            wordForm,
            ipa,
            accent,
            region,
            audioUrl,
            audioFormat,
            featuresJson,
            sourceId);

        _pronunciations.Add(pronunciation);
        Touch();
        return pronunciation;
    }

    public ExampleSentence AddExampleSentence(
        string sourceSentence,
        WordSense? sense = null,
        SenseTranslation? senseTranslation = null,
        string? translatedSentence = null,
        Guid? targetLanguageId = null,
        string? difficultyLevel = null,
        string? note = null,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null)
    {
        var example = new ExampleSentence(
            this,
            sourceSentence,
            sense,
            senseTranslation,
            translatedSentence,
            targetLanguageId,
            difficultyLevel,
            note,
            featuresJson,
            displayOrder,
            sourceId);

        _exampleSentences.Add(example);
        Touch();
        return example;
    }

    public LexicalRelation AddLexicalRelation(
        string relationType,
        Guid targetLanguageId,
        string targetText,
        WordSense? sourceSense = null,
        Word? targetWord = null,
        WordLexeme? targetWordLexeme = null,
        WordSense? targetSense = null,
        LexicalRelationResolutionStatus resolutionStatus = LexicalRelationResolutionStatus.Unresolved,
        string? featuresJson = null,
        int displayOrder = 0,
        Guid? sourceId = null)
    {
        var relation = new LexicalRelation(
            this,
            relationType,
            targetLanguageId,
            targetText,
            sourceSense,
            targetWord,
            targetWordLexeme,
            targetSense,
            resolutionStatus,
            featuresJson,
            displayOrder,
            sourceId);

        _lexicalRelations.Add(relation);
        Touch();
        return relation;
    }

    public DictionaryComponentState AddComponentState(
        DictionaryComponentType componentType,
        DictionaryComponentCoverageStatus coverageStatus,
        DictionaryComponentReviewStatus reviewStatus,
        string completenessProfileVersion,
        WordSense? wordSense = null,
        Guid? referenceLanguageId = null,
        int contentRevision = 1,
        int? reviewedRevision = null,
        Guid? lastReviewSourceId = null,
        DateTime? lastReviewedAtUtc = null,
        DateTime? nextReviewAtUtc = null)
    {
        var componentState = new DictionaryComponentState(
            this,
            componentType,
            coverageStatus,
            reviewStatus,
            completenessProfileVersion,
            wordSense,
            referenceLanguageId,
            contentRevision,
            reviewedRevision,
            lastReviewSourceId,
            lastReviewedAtUtc,
            nextReviewAtUtc);

        _componentStates.Add(componentState);
        Touch();
        return componentState;
    }

    private void Touch()
    {
        UpdatedAtUtc = DomainGuard.UtcNow();
    }
}
