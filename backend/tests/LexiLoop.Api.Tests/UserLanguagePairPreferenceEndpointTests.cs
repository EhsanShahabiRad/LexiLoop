using System.Reflection;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Languages;
using LexiLoop.Application.UserLanguagePairs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Tests;

public sealed class UserLanguagePairPreferenceEndpointTests
{
    [Theory]
    [InlineData("selected", 200)]
    [InlineData("missing_or_foreign", 404)]
    [InlineData("inactive", 400)]
    public async Task PreferredPairMapsServiceOutcomesAndPassesOnlyThePairId(string mode, int status)
    {
        var service = new Pairs(mode); var id = Guid.NewGuid(); using var cancel = new CancellationTokenSource();
        var response = (await new UserLanguagePairsController(service).SetPreferredLanguagePair(id, cancel.Token)).Result!;
        Assert.Equal(status, response is StatusCodeResult code ? code.StatusCode : ((ObjectResult)response).StatusCode);
        Assert.Equal(id, service.RequestedId); Assert.Equal(cancel.Token, service.Token);
        if (status == 200) Assert.True(((UserLanguagePairDto)((OkObjectResult)response).Value!).IsPreferred);
    }

    [Fact]
    public void PreferenceEndpointIsAnAuthenticatedPutWithoutAClientUserId()
    {
        var method = typeof(UserLanguagePairsController).GetMethod("SetPreferredLanguagePair")!;
        Assert.NotNull(method.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal("{languagePairId:guid}/preferred", method.GetCustomAttribute<HttpPutAttribute>()!.Template);
        Assert.Equal(new[] { typeof(Guid), typeof(CancellationToken) }, method.GetParameters().Select(p => p.ParameterType));
    }

    private sealed class Pairs(string mode) : IUserLanguagePairService
    {
        internal Guid RequestedId; internal CancellationToken Token;
        public Task<UserLanguagePairDto?> SetPreferredLanguagePairAsync(Guid languagePairId, CancellationToken cancellationToken = default)
        {
            RequestedId = languagePairId; Token = cancellationToken;
            if (mode == "inactive") throw new ApplicationValidationException("Inactive language.");
            if (mode == "missing_or_foreign") return Task.FromResult<UserLanguagePairDto?>(null);
            var language = new LanguageDto(Guid.NewGuid(), "de", "German", "Deutsch", 1);
            return Task.FromResult<UserLanguagePairDto?>(new(languagePairId, language, language with { Code = "en" }, DateTime.UtcNow) { IsPreferred = true });
        }
        public Task<IReadOnlyList<UserLanguagePairDto>> GetLanguagePairsAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException();
        public Task<UserLanguagePairDto> CreateLanguagePairAsync(CreateUserLanguagePairRequest request, CancellationToken cancellationToken = default) => throw new InvalidOperationException();
    }
}
