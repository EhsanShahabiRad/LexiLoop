using System.Net;
using System.Text;
using System.Text.Json;
using LexiLoop.Research.Evaluation;

namespace LexiLoop.Research.Tests;

public sealed class BenchmarkHttpDiagnosticsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HttpFailureKeepsSafeDiagnosticsWithoutChangingBillingOrRetryRules(bool countFailure)
    {
        using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddHours(1));
        var sends = 0;
        using var http = new HttpClient(new BenchmarkDirectTests.Handler((_, _) =>
        {
            sends++;
            return Task.FromResult(!countFailure && sends == 1
                ? BenchmarkDirectTests.Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":100}")
                : new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Content = new StringContent("{\"error\":{\"code\":\"insufficient_quota\",\"type\":\"rate_limit_exceeded\",\"message\":\"PRIVATE_ERROR_SENTINEL\"}}", Encoding.UTF8, "application/json")
                });
        }));
        var client = new BenchmarkDirectClient(http, () => "synthetic-test", BenchmarkDirectTests.Profile, ledger);
        var error = await Assert.ThrowsAsync<BenchmarkException>(() => client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
        Assert.Equal("provider_http_failure", error.Code);
        Assert.Equal(new BenchmarkHttpFailure(429, "insufficient_quota", "rate_limit_exceeded"), error.HttpFailure);
        var call = client.Calls.Last();
        Assert.Equal(error.HttpFailure, call.HttpFailure);
        Assert.DoesNotContain("PRIVATE_ERROR_SENTINEL", JsonSerializer.Serialize(client.Calls, BenchmarkProtocol.Json));
        if (countFailure)
        {
            Assert.Equal("failed", call.State);
            Assert.Equal(0m, call.ActualUsd);
            Assert.Equal(5m, ledger.Remaining);
            Assert.Equal(1, sends);
        }
        else
        {
            Assert.Equal("unknown", call.State);
            Assert.Null(call.ActualUsd);
            Assert.True(call.ReservedUsd > 0);
            Assert.Throws<BenchmarkException>(ledger.EnsureOpen);
            await Assert.ThrowsAsync<BenchmarkException>(() => client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
            Assert.Equal(2, sends);
        }
        var trial = new BenchmarkTrial(1, "direct_llm", "cold", 1, "case", "query", "de", null, [], client.Calls, null);
        var run = new BenchmarkRun(BenchmarkProtocol.Version, Guid.NewGuid(), "fixture", "synthetic", "synthetic_fixture",
            BenchmarkProtocol.Boundary, DateTime.UtcNow, DateTime.UtcNow, BenchmarkTests.Plan(), new Dictionary<string, string>(), [trial], [], false, null);
        var csv = BenchmarkExport.CallsCsv(run);
        Assert.Contains("provider_http_status", csv);
        Assert.Contains("insufficient_quota", csv);
        Assert.DoesNotContain("PRIVATE_ERROR_SENTINEL", csv);
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("oversized")]
    [InlineData("unknown_identifiers")]
    public async Task DiagnosticFailureNeverExportsRawBodyOrReleasesUnknownGeneration(string failure)
    {
        using var ledger = new BenchmarkLedger(5, DateTime.UtcNow.AddHours(1));
        var sends = 0;
        var body = failure == "oversized" ? new string('x', 20000) : failure == "malformed" ? "not-json-PRIVATE_SENTINEL"
            : "{\"error\":{\"code\":\"PRIVATE_SENTINEL\",\"type\":\"PRIVATE_SENTINEL\",\"message\":\"PRIVATE_SENTINEL\"}}";
        using var http = new HttpClient(new BenchmarkDirectTests.Handler((_, _) => Task.FromResult(++sends == 1
            ? BenchmarkDirectTests.Reply("{\"object\":\"response.input_tokens\",\"input_tokens\":100}")
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent(body) })));
        var client = new BenchmarkDirectClient(http, () => "synthetic-test", BenchmarkDirectTests.Profile, ledger);
        var error = await Assert.ThrowsAsync<BenchmarkException>(() => client.ResolveAsync(BenchmarkTests.Plan().Cases[0], default));
        Assert.Equal(new BenchmarkHttpFailure(503), error.HttpFailure);
        Assert.Equal("unknown", client.Calls.Last().State);
        Assert.Null(client.Calls.Last().ActualUsd);
        Assert.Throws<BenchmarkException>(ledger.EnsureOpen);
        Assert.DoesNotContain("PRIVATE_SENTINEL", JsonSerializer.Serialize(client.Calls, BenchmarkProtocol.Json));
        Assert.Equal(2, sends);
    }
}
