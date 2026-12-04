using LexiLoop.Application.Common.Interfaces;

namespace LexiLoop.Application.Authentication;

public sealed record AuthenticatedIdentity(string Subject, string Email, string? DisplayName,
    string? PhotoUrl, bool IsEmailVerified, DateTime AuthenticatedAtUtc);

public sealed record AuthenticatedUserDto(Guid Id, string Email, string? DisplayName,
    string? PhotoUrl, bool IsEmailVerified, string Role);

public interface IUserSessionService
{
    Task<AuthenticatedUserDto?> FindAsync(string subject, CancellationToken token = default);
    Task<AuthenticatedUserDto> SynchronizeAsync(AuthenticatedIdentity identity, CancellationToken token = default);
}

// Scoped to one verified request; background work never inherits a learner identity.
public sealed class CurrentUserContext : ICurrentUserService
{
    public AuthenticatedIdentity? Identity { get; private set; }
    private Guid? userId;
    public Guid UserId => userId ?? throw new InvalidOperationException("An authenticated local user is required.");

    public void Authenticate(AuthenticatedIdentity identity)
    {
        if (Identity is not null && Identity.Subject != identity.Subject)
            throw new InvalidOperationException("A request cannot change identity.");
        Identity = identity;
    }

    public void Resolve(Guid id)
    {
        if (Identity is null || id == Guid.Empty || userId.HasValue && userId != id)
            throw new InvalidOperationException("Invalid local user binding.");
        userId = id;
    }
}
