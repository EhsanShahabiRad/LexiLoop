using System.Data.Common;
using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.RegularExpressions;
using LexiLoop.Application.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace LexiLoop.Api.Authentication;

public static class FirebaseAuthenticationExtensions
{
    public const string LocalUserId = "lexiloop_local_user";
    public const string LocalRole = "lexiloop_local_role";

    public static IServiceCollection AddFirebaseAuthentication(this IServiceCollection services, string projectId)
    {
        if (!Regex.IsMatch(projectId ?? "", "^[a-z][a-z0-9-]{4,28}[a-z0-9]$"))
            throw new InvalidOperationException("FIREBASE_PROJECT_ID is missing or invalid.");
        var issuer = $"https://securetoken.google.com/{projectId}";
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.Authority = issuer;
            options.Audience = projectId;
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            options.SaveToken = false;
            options.TokenValidationParameters = new()
            {
                ValidateIssuer = true, ValidIssuer = issuer,
                ValidateAudience = true, ValidAudience = projectId,
                ValidateLifetime = true, RequireExpirationTime = true,
                ValidateIssuerSigningKey = true, RequireSignedTokens = true,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "name", RoleClaimType = LocalRole
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var principal = context.Principal!;
                    var subject = principal.FindFirstValue("sub");
                    var email = principal.FindFirstValue("email");
                    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    if (string.IsNullOrWhiteSpace(subject) || subject != subject.Trim() || subject.Length > 128 || subject.Any(char.IsControl)
                        || email is null || email.Length > 320 || !MailAddress.TryCreate(email, out var address)
                        || address.Address != email || !bool.TryParse(principal.FindFirstValue("email_verified"), out var verified)
                        || !verified || !Timestamp(principal, "auth_time", now, out var authTime)
                        || !Timestamp(principal, "iat", now, out _))
                    { context.Fail("A verified Firebase identity is required."); return; }

                    var name = principal.FindFirstValue("name");
                    var picture = principal.FindFirstValue("picture");
                    if (name?.Length > 512 || name?.Any(char.IsControl) == true
                        || picture is not null && (picture.Length > 2048
                            || !Uri.TryCreate(picture, UriKind.Absolute, out var photo) || photo.Scheme != "https"))
                    { context.Fail("Invalid identity profile."); return; }

                    foreach (var claims in principal.Identities)
                        foreach (var claim in claims.Claims.Where(c => c.Type is LocalUserId or LocalRole
                            or ClaimTypes.Role or "role" or "roles").ToArray()) claims.RemoveClaim(claim);
                    var current = context.HttpContext.RequestServices.GetRequiredService<CurrentUserContext>();
                    current.Authenticate(new(subject, email, name, picture, true,
                        DateTimeOffset.FromUnixTimeSeconds(authTime).UtcDateTime));
                    var cancellationToken = context.HttpContext.RequestAborted;
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var local = await context.HttpContext.RequestServices.GetRequiredService<IUserSessionService>()
                            .FindAsync(subject, cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (local is not null)
                        {
                            current.Resolve(local.Id);
                            ((ClaimsIdentity)principal.Identity!).AddClaims([
                                new(LocalUserId, local.Id.ToString()), new(LocalRole, local.Role)]);
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        context.NoResult();
                    }
                    catch (Exception exception) when (exception is DbException or OperationCanceledException)
                    {
                        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                        context.Fail("Identity storage is unavailable.");
                    }
                },
                OnChallenge = context =>
                {
                    if (context.HttpContext.RequestAborted.IsCancellationRequested)
                    {
                        context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
                        context.HandleResponse();
                    }
                    else if (context.Response.StatusCode == StatusCodes.Status503ServiceUnavailable)
                        context.HandleResponse();
                    return Task.CompletedTask;
                }
            };
        });
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
                .RequireClaim(LocalUserId).Build();
        });
        return services;
    }

    private static bool Timestamp(ClaimsPrincipal principal, string name, long now, out long value) =>
        long.TryParse(principal.FindFirstValue(name), NumberStyles.None, CultureInfo.InvariantCulture, out value)
        && value > 0 && value <= now + 30;
}
