using System.Net;
using System.Text;
using System.Text.Json;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkEvidenceArchiveTests
{
    private static string DirectoryPath() => Path.Combine(Path.GetTempPath(), "lexiloop-wire-test-" + Guid.NewGuid().ToString("N"));
    private sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(respond(request));
    }
    [Fact]
    public async Task OriginalBodiesAreUnchangedAndCompleteBindingIsRetainedWithoutHeaders()
    {
        var directory = DirectoryPath(); var archive = new BenchmarkEvidenceArchive(directory);
        archive.BeginTrial("hybrid", "empty", "000001");
        const string input = "{\"model\":\"fake\",\"input\":\"original candidate and verifier references\"}";
        const string output = "{\"output\":[{\"content\":[{\"text\":\"original candidate\"}]}]}";
        using var http = new HttpClient(archive.Wrap(new Fake(request =>
        {
            Assert.Equal(input, request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return new(HttpStatusCode.OK) { Content = new StringContent(output, Encoding.UTF8, "application/json") };
        })));
        http.DefaultRequestHeaders.Authorization = new("Bearer", "synthetic-private-header");
        using var response = await http.PostAsync("https://api.openai.com/v1/responses", new StringContent(input));
        Assert.Equal(output, await response.Content.ReadAsStringAsync());
        var files = Directory.GetFiles(directory); Assert.Equal(2, files.Length);
        var all = string.Join("", await Task.WhenAll(files.Select(f => File.ReadAllTextAsync(f))));
        Assert.DoesNotContain("synthetic-private-header", all); Assert.DoesNotContain("Authorization", all);
        using var stored = JsonDocument.Parse(await File.ReadAllTextAsync(files.Single(f => f.EndsWith(".response.json"))));
        Assert.Equal("000001", stored.RootElement.GetProperty("binding").GetProperty("trialId").GetString());
        Assert.Equal("original candidate", stored.RootElement.GetProperty("body").GetProperty("output")[0].GetProperty("content")[0].GetProperty("text").GetString());
    }
    [Fact]
    public async Task ErrorArchiveOnlyKeepsStatusAndBoundedClassifications()
    {
        var directory = DirectoryPath(); var archive = new BenchmarkEvidenceArchive(directory);
        archive.BeginTrial("direct_llm", "empty", "000002");
        const string output = "{\"error\":{\"message\":\"private unrestricted body\",\"code\":\"rate_limit_exceeded\",\"type\":\"rate_limit_error\"}}";
        using var http = new HttpClient(archive.Wrap(new Fake(_ => new(HttpStatusCode.TooManyRequests)
            { Content = new StringContent(output) })));
        using var response = await http.PostAsync("https://api.openai.com/v1/responses", new StringContent("{}"));
        Assert.Equal(output, await response.Content.ReadAsStringAsync());
        var stored = await File.ReadAllTextAsync(Directory.GetFiles(directory, "*.response.json").Single());
        Assert.Contains("429", stored); Assert.Contains("rate_limit_exceeded", stored);
        Assert.DoesNotContain("private unrestricted body", stored); Assert.DoesNotContain("message", stored);
    }
    [Fact]
    public async Task CountCallsAndConcurrentCallsHaveUniqueAppendOnlyEvidence()
    {
        var directory = DirectoryPath(); var archive = new BenchmarkEvidenceArchive(directory);
        archive.BeginTrial("direct_llm", "empty", "000003");
        using var http = new HttpClient(archive.Wrap(new Fake(_ => new(HttpStatusCode.OK) { Content = new StringContent("{\"input_tokens\":5}") })));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => http.PostAsync("https://api.openai.com/v1/responses/input_tokens", new StringContent("{}"))));
        Assert.Equal(8, Directory.GetFiles(directory).Length);
        Assert.Equal(4, Directory.GetFiles(directory, "*.request.json").Length);
    }
    [Fact]
    public async Task WrongEndpointAndMissingTrialNeverDispatch()
    {
        var calls = 0; var archive = new BenchmarkEvidenceArchive(DirectoryPath());
        using var http = new HttpClient(archive.Wrap(new Fake(_ => { calls++; return new(HttpStatusCode.OK); })));
        await Assert.ThrowsAsync<BenchmarkException>(() => http.PostAsync("https://api.openai.com/v1/responses", new StringContent("{}")));
        archive.BeginTrial("hybrid", "empty", "000004");
        await Assert.ThrowsAsync<BenchmarkException>(() => http.PostAsync("https://example.com/v1/responses", new StringContent("{}")));
        Assert.Equal(0, calls);
    }
    [Fact]
    public async Task NetworkFailureRecordsNoInventedResponseAndDoesNotRetry()
    {
        var calls = 0; var directory = DirectoryPath(); var archive = new BenchmarkEvidenceArchive(directory);
        archive.BeginTrial("hybrid", "empty", "000005");
        using var http = new HttpClient(archive.Wrap(new Fake(_ => { calls++; throw new HttpRequestException("private error detail"); })));
        await Assert.ThrowsAsync<HttpRequestException>(() => http.PostAsync("https://api.openai.com/v1/responses", new StringContent("{}")));
        Assert.Equal(1, calls); Assert.Empty(Directory.GetFiles(directory, "*.response.json"));
        var failure = await File.ReadAllTextAsync(Directory.GetFiles(directory, "*.failure.json").Single());
        Assert.Contains("unknown_if_dispatched_no_retry", failure); Assert.DoesNotContain("private error detail", failure);
    }
    [Fact]
    public async Task MalformedSuccessfulBodyReachesCallerUnchangedWithoutUnrestrictedArchiveText()
    {
        var directory = DirectoryPath(); var archive = new BenchmarkEvidenceArchive(directory);
        archive.BeginTrial("hybrid", "empty", "000006");
        const string malformed = "private malformed provider text";
        using var http = new HttpClient(archive.Wrap(new Fake(_ => new(HttpStatusCode.OK) { Content = new StringContent(malformed) })));
        using var response = await http.PostAsync("https://api.openai.com/v1/responses", new StringContent("{}"));
        Assert.Equal(malformed, await response.Content.ReadAsStringAsync());
        var stored = await File.ReadAllTextAsync(Directory.GetFiles(directory, "*.response.json").Single());
        Assert.Contains("unavailableMalformedJson", stored); Assert.DoesNotContain(malformed, stored);
    }
    [Fact]
    public void DisabledApprovalStillFailsBeforeCredentialLookup()
    {
        var calls = 0;
        var profile = BenchmarkDirectTests.Profile;
        var approval = new BenchmarkApproval(Guid.NewGuid(), BenchmarkTests.Plan(), profile, profile, profile, 0,
            DateTime.UtcNow.AddHours(1), false, false);
        Assert.Throws<BenchmarkException>(() => new BenchmarkLiveFactory(approval, () => { calls++; return "never-read"; }, DirectoryPath(), new(DirectoryPath())));
        Assert.Equal(0, calls);
    }
}
