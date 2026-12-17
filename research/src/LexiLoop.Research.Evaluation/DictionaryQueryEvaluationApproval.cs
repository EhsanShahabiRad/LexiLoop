using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Research.Evaluation;

public sealed record DictionaryQueryEvaluationApproval(DictionaryEvaluationApproval Budget,
    string Model, string ServiceTier, string ReasoningEffort, decimal InputUsdPerMillionTokens,
    decimal OutputUsdPerMillionTokens, DateTime PricingVerifiedAtUtc, string PricingSourceUrl)
{
    public void Validate(DateTime utcNow)
    {
        Budget.Validate(utcNow);
        if (Model != OpenAiDictionaryPolicy.Model || ServiceTier != "default" || ReasoningEffort != "none"
            || InputUsdPerMillionTokens != OpenAiDictionaryPolicy.InputUsdPerToken * 1_000_000m
            || OutputUsdPerMillionTokens != OpenAiDictionaryPolicy.OutputUsdPerToken * 1_000_000m
            || PricingSourceUrl != "https://developers.openai.com/api/docs/models/gpt-6-luna"
            || PricingVerifiedAtUtc.Kind != DateTimeKind.Utc || PricingVerifiedAtUtc > utcNow
            || utcNow - PricingVerifiedAtUtc > TimeSpan.FromDays(1))
            throw new InvalidOperationException("Current official pricing evidence for the unchanged model, tier and reasoning policy is required.");
    }

    public async Task VerifyFxAsync(HttpClient client, DateTime utcNow, CancellationToken token = default)
    {
        Validate(utcNow);
        using var response = await client.GetAsync(Budget.FxSourceUrl, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 65536)
            throw new InvalidOperationException("The current official ECB conversion could not be verified.");
        await using var source = await response.Content.ReadAsStreamAsync(token);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        while (true)
        {
            var read = await source.ReadAsync(chunk, token);
            if (read == 0) break;
            if (buffer.Length + read > 65536) throw new InvalidOperationException("The ECB response is oversized.");
            buffer.Write(chunk, 0, read);
        }
        buffer.Position = 0;
        using var reader = XmlReader.Create(buffer, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var document = XDocument.Load(reader);
        var daily = document.Descendants().Single(item => item.Name.LocalName == "Cube" && item.Attribute("time") is not null);
        var date = DateOnly.ParseExact(daily.Attribute("time")!.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var usd = decimal.Parse(daily.Elements().Single(item => item.Attribute("currency")?.Value == "USD")
            .Attribute("rate")!.Value, CultureInfo.InvariantCulture);
        if (date != Budget.FxDate || usd != Budget.UsdPerEur)
            throw new InvalidOperationException("The approved conversion does not match the current official ECB publication.");
    }

    public void RequireMatchingExecutionModels()
    {
        if (OpenAiDictionaryModels.Default.ContentModel != Model)
            throw new InvalidOperationException("The historical single-model approval does not authorize current mixed-model execution. A matching multi-model evaluation policy is required.");
    }
}
