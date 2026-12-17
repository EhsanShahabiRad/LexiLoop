using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using LexiLoop.Api.Authentication;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Authentication;
using LexiLoop.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace LexiLoop.Api.Tests;

public sealed class FirebaseAuthenticationTests
{
    private const string Project = "lexiloop-auth-tests";
    private const string Issuer = "https://securetoken.google.com/" + Project;

    [Fact]
    public async Task Review_queue_and_grading_require_authentication_before_controller_or_storage_access()
    {
        await using var f = await Fixture.Start();
        using var queue = await f.Client.GetAsync("/api/user/review?languagePairId=" + Guid.NewGuid());
        using var grade = await f.Client.PostAsJsonAsync("/api/user/review/" + Guid.NewGuid(),
            new { languagePairId = Guid.NewGuid(), expectedReviewCount = 0, wasCorrect = true });
        Assert.Equal(HttpStatusCode.Unauthorized, queue.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, grade.StatusCode);
        Assert.Equal(0, f.Users.Reads); Assert.Equal(0, f.Users.Writes);
    }

    [Theory]
    [InlineData("missing")][InlineData("malformed")][InlineData("expired")]
    [InlineData("wrong_issuer")][InlineData("wrong_audience")][InlineData("wrong_signature")]
    [InlineData("future")][InlineData("unverified")][InlineData("missing_email")]
    [InlineData("missing_auth_time")][InlineData("future_auth_time")][InlineData("future_iat")]
    [InlineData("missing_exp")][InlineData("empty_subject")][InlineData("unsigned")][InlineData("wrong_algorithm")]
    public async Task Invalid_credentials_are_rejected_before_user_storage(string mode)
    {
        await using var f = await Fixture.Start();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session");
        if (mode != "missing") request.Headers.Authorization = new("Bearer", f.Token("alice", mode));
        using var response = await f.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, f.Users.Reads);
        Assert.Equal(0, f.Users.Writes);
        Assert.Empty(f.Users.Rows);
        Assert.DoesNotContain("IDX", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Session_uses_verified_UID_ignores_client_role_and_creates_no_learner_state()
    {
        await using var f = await Fixture.Start();
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", f.Token("alice", "spoof_role"));
        using var blocked = await f.Client.GetAsync("/test/me");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Empty(f.Users.Rows); // Authenticated GET does not provision users.

        using var session = await f.Client.PostAsJsonAsync("/api/auth/session",
            new { role = "admin", userId = Guid.NewGuid(), firebaseUid = "someone-else" });
        Assert.Equal(HttpStatusCode.OK, session.StatusCode);
        var user = (await session.Content.ReadFromJsonAsync<AuthenticatedUserDto>())!;
        Assert.Equal("user", user.Role);
        Assert.Equal("alice@example.test", user.Email);
        Assert.Single(f.Users.Rows);
        using var repeated = await f.Client.PostAsync("/api/auth/session", null);
        Assert.Equal(user.Id, (await repeated.Content.ReadFromJsonAsync<AuthenticatedUserDto>())!.Id);
        using var me = await f.Client.GetAsync("/test/me");
        Assert.Equal(user.Id, await me.Content.ReadFromJsonAsync<Guid>());
        using var admin = await f.Client.GetAsync("/test/admin");
        Assert.Equal(HttpStatusCode.Forbidden, admin.StatusCode);
    }

    [Fact]
    public async Task Concurrent_users_have_distinct_request_scopes_and_local_ids()
    {
        await using var f = await Fixture.Start();
        foreach (var subject in new[] { "alice", "bob" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session");
            request.Headers.Authorization = new("Bearer", f.Token(subject));
            using var response = await f.Client.SendAsync(request);
            response.EnsureSuccessStatusCode();
        }
        await Task.WhenAll(Enumerable.Range(0, 20).Select(async i =>
        {
            var subject = i % 2 == 0 ? "alice" : "bob";
            using var request = new HttpRequestMessage(HttpMethod.Get, "/test/me");
            request.Headers.Authorization = new("Bearer", f.Token(subject));
            using var response = await f.Client.SendAsync(request);
            Assert.Equal(f.Users.Rows[subject].Id, await response.Content.ReadFromJsonAsync<Guid>());
        }));
        Assert.NotEqual(f.Users.Rows["alice"].Id, f.Users.Rows["bob"].Id);
    }

    [Fact]
    public async Task User_storage_failure_is_unavailable_without_leaking_details()
    {
        await using var f = await Fixture.Start();
        f.Users.Unavailable = true;
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", f.Token("alice"));
        using var response = await f.Client.PostAsync("/api/auth/session", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("PRIVATE", await response.Content.ReadAsStringAsync());
        Assert.Empty(f.Users.Rows);
    }

    [Theory]
    [InlineData("before", 0)]
    [InlineData("during", 1)]
    [InlineData("after", 1)]
    public async Task Aborted_request_does_not_log_a_token_failure_or_provision_a_user(string timing, int reads)
    {
        await using var f = await Fixture.Start(timing);
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", f.Token("alice"));
        using var response = await f.Client.PostAsync("/api/auth/session", null);
        Assert.Equal(499, (int)response.StatusCode);
        Assert.Equal(reads, f.Users.Reads);
        Assert.Equal(0, f.Users.Writes);
        Assert.Empty(f.Users.Rows);
        Assert.DoesNotContain("PRIVATE", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain(f.Logs.Entries, entry => entry.Category == typeof(JwtBearerHandler).FullName
            && (entry.EventId.Id == 3 || entry.Exception is OperationCanceledException));
    }

    [Fact]
    public async Task Storage_cancellation_without_request_abort_is_unavailable_without_leaking_details()
    {
        await using var f = await Fixture.Start("storage");
        f.Client.DefaultRequestHeaders.Authorization = new("Bearer", f.Token("alice"));
        using var response = await f.Client.PostAsync("/api/auth/session", null);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, f.Users.Reads);
        Assert.Equal(0, f.Users.Writes);
        Assert.Empty(f.Users.Rows);
        Assert.DoesNotContain("PRIVATE", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain(f.Logs.Entries, entry => entry.Category == typeof(JwtBearerHandler).FullName
            && (entry.EventId.Id == 3 || entry.Exception is OperationCanceledException));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly RSA rsa = RSA.Create(2048);
        private readonly WebApplication app;
        internal readonly Users Users;
        internal readonly HttpClient Client;
        internal readonly Logs Logs;
        private Fixture(WebApplication app, Users users, HttpClient client, Logs logs)
        { this.app = app; Users = users; Client = client; Logs = logs; }

        internal static async Task<Fixture> Start(string cancellation = "")
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { EnvironmentName = "Testing", ApplicationName = typeof(AuthController).Assembly.FullName });
            builder.Logging.ClearProviders();
            var logs = new Logs();
            builder.Logging.AddProvider(logs);
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var users = new Users { Cancellation = cancellation };
            builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
            builder.Services.AddScoped<CurrentUserContext>();
            builder.Services.AddScoped<ICurrentUserService>(p => p.GetRequiredService<CurrentUserContext>());
            builder.Services.AddSingleton<IUserSessionService>(users);
            builder.Services.AddFirebaseAuthentication(Project);
            var app = builder.Build();
            var fixture = new Fixture(app, users, new HttpClient(), logs);
            var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
            configuration.SigningKeys.Add(new RsaSecurityKey(fixture.rsa) { KeyId = "fixture" });
            app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<JwtBearerOptions>>()
                .Get(JwtBearerDefaults.AuthenticationScheme).ConfigurationManager =
                    new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            if (cancellation is "before" or "during" or "after")
                app.Use(async (http, next) =>
                {
                    using var aborted = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
                    http.RequestAborted = aborted.Token;
                    users.Abort = aborted.Cancel;
                    if (cancellation == "before") aborted.Cancel();
                    await next(http);
                });
            app.UseAuthentication(); app.UseAuthorization();
            app.MapControllers();
            app.MapGet("/test/me", (ICurrentUserService current) => current.UserId);
            app.MapGet("/test/admin", () => Results.Ok()).RequireAuthorization(p => p.RequireRole("admin"));
            await app.StartAsync();
            fixture.Client.BaseAddress = new Uri(app.Services.GetRequiredService<IServer>().Features
                .Get<IServerAddressesFeature>()!.Addresses.Single());
            return fixture;
        }

        internal string Token(string subject, string mode = "")
        {
            if (mode == "malformed") return "invalid-token";
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var payload = new JwtPayload
            {
                ["iss"] = mode == "wrong_issuer" ? "https://wrong.example" : Issuer,
                ["aud"] = mode == "wrong_audience" ? "wrong-project" : Project,
                ["sub"] = mode == "empty_subject" ? "" : subject,
                ["iat"] = mode == "future_iat" ? now + 3600 : now,
                ["auth_time"] = mode == "future_auth_time" ? now + 3600 : now,
                ["nbf"] = mode == "future" ? now + 3600 : now - 60,
                ["exp"] = mode == "expired" ? now - 120 : now + 3600,
                ["email"] = subject + "@example.test",
                ["email_verified"] = mode != "unverified",
                ["name"] = subject
            };
            if (mode == "missing_auth_time") payload.Remove("auth_time");
            if (mode == "missing_exp") payload.Remove("exp");
            if (mode == "missing_email") payload.Remove("email");
            if (mode == "spoof_role")
            {
                payload["role"] = "admin"; payload[FirebaseAuthenticationExtensions.LocalRole] = "admin";
                payload[FirebaseAuthenticationExtensions.LocalUserId] = Guid.NewGuid().ToString();
            }
            using var other = RSA.Create(2048);
            SigningCredentials? signing = mode == "unsigned" ? null : mode == "wrong_algorithm"
                ? new(new SymmetricSecurityKey(new byte[64]), SecurityAlgorithms.HmacSha256)
                : new(new RsaSecurityKey(mode == "wrong_signature" ? other : rsa) { KeyId = "fixture" },
                    SecurityAlgorithms.RsaSha256);
            return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(new JwtHeader(signing), payload));
        }

        public async ValueTask DisposeAsync() { Client.Dispose(); await app.DisposeAsync(); rsa.Dispose(); }
    }

    private sealed class Users : IUserSessionService
    {
        internal readonly ConcurrentDictionary<string, AuthenticatedUserDto> Rows = new();
        internal int Reads, Writes;
        internal bool Unavailable;
        internal string Cancellation = "";
        internal Action? Abort;
        public Task<AuthenticatedUserDto?> FindAsync(string subject, CancellationToken token = default)
        {
            Interlocked.Increment(ref Reads);
            if (Unavailable) throw new Npgsql.NpgsqlException("PRIVATE storage detail");
            if (Cancellation == "storage") throw new OperationCanceledException("PRIVATE storage cancellation");
            if (Cancellation == "during") Abort!();
            token.ThrowIfCancellationRequested();
            if (Cancellation == "after") Abort!();
            return Task.FromResult(Rows.GetValueOrDefault(subject));
        }
        public Task<AuthenticatedUserDto> SynchronizeAsync(AuthenticatedIdentity identity, CancellationToken token = default)
        {
            Interlocked.Increment(ref Writes);
            return Task.FromResult(Rows.GetOrAdd(identity.Subject, _ =>
                new(Guid.NewGuid(), identity.Email, identity.DisplayName, identity.PhotoUrl, identity.IsEmailVerified, "user")));
        }
    }

    private sealed class Logs : ILoggerProvider
    {
        internal readonly ConcurrentQueue<(string Category, EventId EventId, Exception? Exception)> Entries = new();
        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Entries);
        public void Dispose() { }

        private sealed class Logger(string category,
            ConcurrentQueue<(string Category, EventId EventId, Exception? Exception)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => entries.Enqueue((category, eventId, exception));
        }
    }
}
