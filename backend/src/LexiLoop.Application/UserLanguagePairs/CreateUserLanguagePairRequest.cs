namespace LexiLoop.Application.UserLanguagePairs;

public sealed record CreateUserLanguagePairRequest(
    Guid SourceLanguageId,
    Guid TargetLanguageId);
