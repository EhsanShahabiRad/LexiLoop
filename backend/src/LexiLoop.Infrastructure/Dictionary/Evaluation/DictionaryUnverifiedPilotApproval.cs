using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Dictionary.Evaluation;

public sealed record DictionaryUnverifiedPilotApproval(DictionaryQueryEvaluationApproval Policy,
    DateTime ExpiresAtUtc, bool UnverifiedQualityAcknowledged)
{
    public const string Mode = "lexiloop-unverified-local-pilot-v1";

    public void Validate(DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc || !UnverifiedQualityAcknowledged
            || ExpiresAtUtc.Kind != DateTimeKind.Utc || ExpiresAtUtc <= utcNow
            || ExpiresAtUtc > utcNow.AddSeconds(DictionaryQueryCapacity.RootLifetimeSeconds))
            throw new InvalidOperationException("An explicit unverified acknowledgement and a finite local pilot expiry are required.");
        Policy.Validate(utcNow);
    }
}

