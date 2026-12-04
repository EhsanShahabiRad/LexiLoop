using LexiLoop.Application.Authentication;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LexiLoop.Infrastructure.Services;

public sealed class EfUserSessionService(LexiLoopDbContext db) : IUserSessionService
{
    public async Task<AuthenticatedUserDto?> FindAsync(string subject, CancellationToken token = default)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.FirebaseUid == subject, token);
        return user is null ? null : ToDto(user);
    }

    public async Task<AuthenticatedUserDto> SynchronizeAsync(AuthenticatedIdentity identity, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(identity.Subject) || !identity.IsEmailVerified
            || identity.AuthenticatedAtUtc.Kind != DateTimeKind.Utc)
            throw new ApplicationValidationException("A verified identity is required.");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var user = await db.Users.SingleOrDefaultAsync(u => u.FirebaseUid == identity.Subject, token);
            var created = user is null;
            user ??= new User(identity.Subject, identity.Email, identity.DisplayName, identity.PhotoUrl,
                identity.IsEmailVerified, UserRole.User);
            user.SynchronizeIdentity(identity.Email, identity.DisplayName, identity.PhotoUrl,
                identity.IsEmailVerified, identity.AuthenticatedAtUtc);
            if (created) db.Users.Add(user);
            try
            {
                await db.SaveChangesAsync(token);
                return ToDto(user);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                db.Entry(user).State = EntityState.Detached;
                // Only a concurrent insert for the same verified UID can be retried.
                // An email collision never transfers another account's data or privileges.
                if (!created || attempt != 0
                    || !await db.Users.AnyAsync(u => u.FirebaseUid == identity.Subject, token))
                    throw new ConflictException("This identity could not be linked. Sign in to the existing account.");
            }
        }
        throw new ConflictException("The user session could not be synchronized.");
    }

    private static AuthenticatedUserDto ToDto(User user) =>
        new(user.Id, user.Email, user.DisplayName, user.PhotoUrl, user.IsEmailVerified,
            user.Role == UserRole.Admin ? "admin" : "user");
}
