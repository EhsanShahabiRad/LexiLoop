using System.Reflection;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Dictionary;
using Microsoft.AspNetCore.Mvc;

namespace LexiLoop.Api.Tests;

public sealed class ApiAssemblyTests
{
    [Fact]
    public void ApiAssembly_IsLoadable()
    {
        var assembly = Assembly.Load("LexiLoop.Api");

        Assert.Equal("LexiLoop.Api", assembly.GetName().Name);
    }

    [Fact]
    public async Task DictionaryLookupEndpoint_ReturnsExpectedDto()
    {
        var expected = new DictionaryLookupResultDto(
            "house",
            "en",
            "de",
            true,
            false,
            []);
        var controller = new DictionaryController(new FakeDictionaryLookupService(expected));

        var response = await controller.Lookup("en", "de", "house", null, CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(expected, okResult.Value);
    }

    private sealed class FakeDictionaryLookupService(DictionaryLookupResultDto result) : IDictionaryLookupService
    {
        public Task<DictionaryLookupResultDto> LookupAsync(
            DictionaryLookupRequest request,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(result);
        }
    }
}
