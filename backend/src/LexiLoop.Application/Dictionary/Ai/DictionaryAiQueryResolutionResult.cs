using System.Text.Json;

namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiQueryResolutionResult(
    string SchemaVersion,
    string Stage,
    string Status,
    DictionaryAiQueryResolutionData? Data,
    IReadOnlyList<JsonElement> CorrectionProposals,
    string? ReasonCode);

public sealed record DictionaryAiQueryResolutionData(
    string InputKind,
    IReadOnlyList<DictionaryAiQueryResolutionCandidate> Candidates);

public sealed record DictionaryAiQueryResolutionCandidate(
    string Lemma,
    string PartOfSpeechCode,
    string EntryKind,
    string MatchType,
    string MatchedText);
