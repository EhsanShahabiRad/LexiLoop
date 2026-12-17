using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using LexiLoop.Api.Authentication;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Collections;
using LexiLoop.Application.Learning;
using LexiLoop.Application.UserLanguagePairs;
using LexiLoop.Application.UserVocabulary;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace LexiLoop.Api.Tests;

public sealed class StabilizationPostgresFactAttribute : FactAttribute
{
    public StabilizationPostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("LEXILOOP_STABILIZATION_POSTGRES") != "1")
            Skip = "Requires the explicitly guarded disposable PostgreSQL cluster on port 55480.";
    }
}

public sealed class DictionaryLearningPostgresHttpTests
{
    [StabilizationPostgresFact]
    public async Task SignedUsersLookupSaveStudyGradeReloadAndSwitchAccountsWithoutLeakingPersonalState()
    {
        var expectedDirectory = Environment.GetEnvironmentVariable("LEXILOOP_STABILIZATION_PGDATA");
        Assert.False(string.IsNullOrWhiteSpace(expectedDirectory));
        var settings = new NpgsqlConnectionStringBuilder
            { Host = "127.0.0.1", Port = 55480, Username = "lexiloop_test", Database = "postgres", Pooling = false };
        await using var admin = new NpgsqlConnection(settings.ConnectionString);
        await admin.OpenAsync();
        await using (var guard = new NpgsqlCommand("SELECT current_user,current_setting('port'),current_setting('data_directory')", admin))
        await using (var reader = await guard.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal("lexiloop_test", reader.GetString(0)); Assert.Equal("55480", reader.GetString(1));
            Assert.Equal(Path.GetFullPath(expectedDirectory!).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(reader.GetString(2)).TrimEnd(Path.DirectorySeparatorChar), ignoreCase: true);
        }
        var databaseName = "lexiloop_stabilization_" + Guid.NewGuid().ToString("N");
        await using (var create = new NpgsqlCommand("CREATE DATABASE " + databaseName, admin))
            await create.ExecuteNonQueryAsync();
        settings.Database = databaseName;
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>().UseNpgsql(settings.ConnectionString).Options;
        await using var db = new LexiLoopDbContext(options);
        await db.Database.MigrateAsync();
        var de = await db.Languages.SingleAsync(language => language.Code == "de");
        var en = await db.Languages.SingleAsync(language => language.Code == "en");
        var verb = await db.PartsOfSpeech.SingleAsync(part => part.Code == "verb");
        var word = new Word("gehen", de.Id);
        var lexeme = word.AddLexeme(verb.Id);
        lexeme.AddForm("inflected", "geht");
        var sense = lexeme.AddSense(de.Id, "sich zu Fuß fortbewegen");
        var go = sense.AddTranslation(en.Id, "go");
        var walk = sense.AddTranslation(en.Id, "walk");
        db.Add(word); await db.SaveChangesAsync();

        const string project = "lexiloop-stabilization-tests";
        const string issuer = "https://securetoken.google.com/" + project;
        using var rsa = RSA.Create(2048);
        var signingKey = new RsaSecurityKey(rsa) { KeyId = "stabilization-fixture" };
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { EnvironmentName = "Testing", ContentRootPath = Path.GetTempPath(), ApplicationName = typeof(AuthController).Assembly.FullName });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:LexiLoopDb"] = settings.ConnectionString });
        builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        builder.Services.AddInfrastructure(builder.Configuration, Path.GetTempPath());
        builder.Services.AddFirebaseAuthentication(project);
        await using var app = builder.Build();
        var configuration = new OpenIdConnectConfiguration { Issuer = issuer };
        configuration.SigningKeys.Add(signingKey);
        app.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme)
            .ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        app.UseAuthentication(); app.UseAuthorization(); app.MapControllers();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new(app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single()) };
        try
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/user/language-pairs")).StatusCode);
            client.DefaultRequestHeaders.Authorization = new("Bearer", "invalid-token");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/user/language-pairs")).StatusCode);
            await SignIn("alice");
            var pair = await Post<UserLanguagePairDto>("/api/user/language-pairs", new { sourceLanguageId = de.Id, targetLanguageId = en.Id });
            (await client.PutAsync("/api/user/language-pairs/" + pair.Id + "/preferred", null)).EnsureSuccessStatusCode();
            Assert.True((await client.GetFromJsonAsync<UserLanguagePairDto[]>("/api/user/language-pairs"))!.Single().IsPreferred);
            foreach (var (query, language) in new[] { ("gehen", "de"), ("geht", "de"), ("go", "en") })
            {
                var response = await client.PostAsJsonAsync("/api/dictionary/resolve",
                    new { text = query, queryLanguage = language, learningLanguage = "de", referenceLanguage = "en" });
                response.EnsureSuccessStatusCode();
                Assert.Contains("gehen", await response.Content.ReadAsStringAsync());
            }
            var personal = await Post<CollectionDto>("/api/collections", new { languagePairId = pair.Id, name = "Personal", color = (string?)null, tags = Array.Empty<string>() });
            var collections = (await client.GetFromJsonAsync<CollectionDto[]>("/api/collections?languagePairId=" + pair.Id))!;
            var leitner = collections.Single(collection => collection.IsSystem);
            var saved = await Post<UserMeaningDto>("/api/user/vocabulary", new SaveUserMeaningRequest(pair.Id, go.Id));
            var custom = await Post<UserMeaningDto>("/api/user/vocabulary", new SaveUserMeaningRequest(pair.Id, walk.Id, personal.Id));
            var deck = (await client.GetFromJsonAsync<LeitnerDeckDto>("/api/user/review?languagePairId=" + pair.Id))!;
            Assert.Equal(1, deck.TotalCount); Assert.Equal(1, deck.DueCount);
            Assert.Equal(saved.Id, Assert.Single(deck.Cards).UserMeaningId);
            Assert.Equal("go", deck.Cards[0].TranslationText);
            var grade = await Post<LeitnerReviewResultDto>("/api/user/review/" + saved.Id, new SubmitLeitnerReviewRequest(pair.Id, 0, true));
            Assert.Equal(2, grade.LeitnerBox); Assert.Equal(1, grade.ReviewCount);
            Assert.InRange((grade.NextReviewAtUtc - DateTime.UtcNow).TotalDays, 2.99, 3.01);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/user/review/" + saved.Id,
                new SubmitLeitnerReviewRequest(pair.Id, 0, true))).StatusCode);
            deck = (await client.GetFromJsonAsync<LeitnerDeckDto>("/api/user/review?languagePairId=" + pair.Id))!;
            Assert.Empty(deck.Cards); Assert.Equal(1, deck.ReviewedCount);

            await SignIn("bob");
            var bobPair = await Post<UserLanguagePairDto>("/api/user/language-pairs", new { sourceLanguageId = de.Id, targetLanguageId = en.Id });
            Assert.Empty((await client.GetFromJsonAsync<LeitnerDeckDto>("/api/user/review?languagePairId=" + bobPair.Id))!.Cards);
            foreach (var path in new[] { "/api/user/vocabulary?languagePairId=" + pair.Id,
                "/api/collections/" + personal.Id + "/items", "/api/user/review?languagePairId=" + pair.Id })
                Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/user/review/" + saved.Id,
                new SubmitLeitnerReviewRequest(bobPair.Id, 1, false))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/user/vocabulary",
                new SaveUserMeaningRequest(pair.Id, go.Id))).StatusCode);

            await SignIn("alice");
            deck = (await client.GetFromJsonAsync<LeitnerDeckDto>("/api/user/review?languagePairId=" + pair.Id))!;
            Assert.Equal(1, deck.ReviewedCount); Assert.Equal(1, deck.CorrectCount);
            (await client.DeleteAsync("/api/collections/" + leitner.Id + "/items/" + saved.Id)).EnsureSuccessStatusCode();
            Assert.Equal(0, (await client.GetFromJsonAsync<LeitnerDeckDto>("/api/user/review?languagePairId=" + pair.Id))!.TotalCount);
            var items = (await client.GetFromJsonAsync<CollectionItemDto[]>("/api/collections/" + personal.Id + "/items"))!;
            Assert.Single(items);
            db.ChangeTracker.Clear();
            Assert.Equal(1, (await db.UserMeanings.SingleAsync(meaning => meaning.Id == saved.Id)).ReviewCount);
            Assert.True(await db.UserMeanings.AnyAsync(meaning => meaning.Id == custom.Id));
            Assert.All(await db.Users.ToArrayAsync(), user => Assert.Equal("User", user.Role.ToString()));
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        }
        finally { await app.StopAsync(); }

        async Task SignIn(string subject)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var payload = new JwtPayload { ["iss"] = issuer, ["aud"] = project, ["sub"] = subject,
                ["iat"] = now, ["auth_time"] = now, ["nbf"] = now - 60, ["exp"] = now + 3600,
                ["email"] = subject + "@example.test", ["email_verified"] = true };
            client.DefaultRequestHeaders.Authorization = new("Bearer", new JwtSecurityTokenHandler().WriteToken(
                new JwtSecurityToken(new JwtHeader(new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256)), payload)));
            (await client.PostAsync("/api/auth/session", null)).EnsureSuccessStatusCode();
        }
        async Task<T> Post<T>(string path, object payload)
        {
            var response = await client.PostAsJsonAsync(path, payload); response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<T>())!;
        }
    }
}
