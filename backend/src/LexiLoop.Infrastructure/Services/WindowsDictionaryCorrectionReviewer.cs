using System.Security.Principal;
using LexiLoop.Application.Dictionary.Review;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Infrastructure.Services;

/// <summary>Private operator-process authorization. Never used by learner HTTP endpoints.</summary>
public sealed class WindowsDictionaryCorrectionReviewer : IDictionaryCorrectionReviewer
{
    public DictionaryReviewer RequireAuthorized()
    {
        if (!OperatingSystem.IsWindows()
            || Environment.GetEnvironmentVariable("LEXILOOP_REVIEW_ENABLED") != "1")
            throw new UnauthorizedAccessException("Local dictionary review is disabled.");
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        var sid = identity.User?.Value;
        var allowed = (Environment.GetEnvironmentVariable("LEXILOOP_REVIEW_ALLOWED_SIDS") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!identity.IsAuthenticated || sid is null || !allowed.Contains(sid, StringComparer.Ordinal))
            throw new UnauthorizedAccessException("The current Windows identity is not an allowed dictionary operator.");
        return new(DictionaryCorrectionReviewerKind.WindowsSid, sid);
    }
}
