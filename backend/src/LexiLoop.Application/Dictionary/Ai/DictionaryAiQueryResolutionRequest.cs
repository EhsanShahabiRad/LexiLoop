namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiQueryResolutionRequest(
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string CompletenessProfileVersion,
    IReadOnlyList<DictionaryAiExistingLexeme> ExistingData)
{
    public string SchemaVersion => DictionaryAiQueryResolutionContract.SchemaVersion;

    public string Stage => DictionaryAiQueryResolutionContract.Stage;
}

public sealed record DictionaryAiExistingLexeme(
    string Reference,
    string Lemma,
    string PartOfSpeechCode,
    string EntryKind);
