using System.Data.Common;
using LexiLoop.Application.Authentication;
using LexiLoop.Application.Common.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/auth")]
public sealed class AuthController(IUserSessionService sessions, CurrentUserContext current) : ControllerBase
{
    // Only verified token claims supply profile data; there is no client-selected UID, user ID or role.
    [HttpPost("session")]
    public async Task<ActionResult<AuthenticatedUserDto>> Synchronize(CancellationToken token)
    {
        if (current.Identity is null) return Unauthorized();
        try
        {
            var user = await sessions.SynchronizeAsync(current.Identity, token);
            current.Resolve(user.Id);
            return Ok(user);
        }
        catch (ConflictException) { return Conflict(new { error = "This identity could not be linked. Sign in to the existing account." }); }
        catch (ApplicationValidationException) { return Unauthorized(); }
        catch (DbException) { return StatusCode(503, new { error = "Identity storage is unavailable." }); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        { return StatusCode(503, new { error = "Identity storage is unavailable." }); }
    }
}
