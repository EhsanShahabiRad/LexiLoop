namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiCorrectionProposal(
    string TargetRef,
    string ReasonCode,
    string? ProposedText,
    string? ProposedLanguage);
