using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Dictionary;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LexiLoop.Api.Tests;

public sealed class DictionaryResolutionEndpointTests
{
    private static readonly DictionaryResolutionRequest Request = new("gehen", "de", "de", "en");

    [Theory]
    [InlineData("resolved", 200)]
    [InlineData("not_found", 200)]
    [InlineData("invalid_input", 400)]
    [InlineData("unavailable", 503)]
    [InlineData("wrong", 500)]
    public async Task Controller_maps_statuses_without_changing_GET_contract(string status, int expectedStatus)
    {
        var result = DictionaryResolutionResultDto.Empty(Request, status);
        var controller = new DictionaryResolutionController(new FakeService(result), NullLogger<DictionaryResolutionController>.Instance);
        var response = await controller.Resolve(Request, CancellationToken.None);
        var actual = Assert.IsAssignableFrom<ObjectResult>(response.Result);
        Assert.Equal(expectedStatus, actual.StatusCode);
        if (status != "wrong")
        {
            Assert.Same(result, actual.Value);
        }
    }

    [Fact]
    public async Task Unexpected_errors_are_safe_and_caller_cancellation_propagates()
    {
        var service = new FakeService(null, new InvalidOperationException("PRIVATE_PROVIDER_PAYLOAD"));
        var controller = new DictionaryResolutionController(service, NullLogger<DictionaryResolutionController>.Instance);
        var response = await controller.Resolve(Request, CancellationToken.None);
        var error = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(500, error.StatusCode);
        Assert.DoesNotContain("PRIVATE_PROVIDER_PAYLOAD", JsonSerializer.Serialize(error.Value));
        Assert.Equal("unavailable", Assert.IsType<DictionaryResolutionResultDto>(error.Value).Status);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        controller = new(new FakeService(null, new OperationCanceledException(cancellation.Token)),
            NullLogger<DictionaryResolutionController>.Instance);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => controller.Resolve(Request, cancellation.Token));
    }

    [Fact]
    public async Task Real_HTTP_route_and_binding_return_typed_results_without_a_database()
    {
        await using var app = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing",
            ContentRootPath = Path.GetTempPath(),
            ApplicationName = typeof(DictionaryResolutionController).Assembly.FullName
        }).BuildTestApplication();
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        var response = await client.PostAsJsonAsync("/api/dictionary/resolve", Request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>();
        Assert.Equal("not_found", result!.Status);

        foreach (var payload in new[]
        {
            "{", "[]", "{\"text\":\"gehen\",\"queryLanguage\":\"de\",\"learningLanguage\":\"de\",\"referenceLanguage\":\"en\",\"sourceId\":\"forbidden\"}"
        })
        {
            var invalid = await client.PostAsync("/api/dictionary/resolve",
                new StringContent(payload, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var failure = await invalid.Content.ReadFromJsonAsync<DictionaryResolutionResultDto>();
            Assert.Equal("invalid_input", failure!.Status);
            Assert.Empty(failure.Matches);
        }
        await app.StopAsync();
    }

    private sealed class FakeService(DictionaryResolutionResultDto? result, Exception? error = null)
        : IDictionaryResolutionService
    {
        public Task<DictionaryResolutionResultDto> ResolveAsync(
            DictionaryResolutionRequest? request, CancellationToken cancellationToken = default) =>
            error is null ? Task.FromResult(result!) : Task.FromException<DictionaryResolutionResultDto>(error);
    }

    internal static WebApplication CreateApplication(WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(DictionaryResolutionController).Assembly);
        builder.Services.AddSingleton<IDictionaryResolutionService>(
            new FakeService(DictionaryResolutionResultDto.Empty(Request, "not_found")));
        var app = builder.Build();
        app.MapControllers();
        return app;
    }
}

internal static class ResolutionTestHost
{
    internal static WebApplication BuildTestApplication(this WebApplicationBuilder builder) =>
        DictionaryResolutionEndpointTests.CreateApplication(builder);
}
