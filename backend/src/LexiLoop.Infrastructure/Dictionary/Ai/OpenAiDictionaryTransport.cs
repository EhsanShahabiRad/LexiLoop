using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Dictionary.Ai;

public sealed class OpenAiDictionaryTransport(HttpClient client, Func<string?> apiKeyAccessor) : IDisposable
{
    internal async Task<Reply> SendAsync(
        string operation, byte[] body, CancellationToken cancellationToken)
    {
        using var request = Prepare(operation, body);
        return await SendAsync(request, cancellationToken);
    }

    internal HttpRequestMessage Prepare(string operation, byte[] body)
    {
        if (operation is not ("responses" or "responses/input_tokens")
            || body.Length > OpenAiDictionaryPolicy.MaxRequestBytes)
        {
            throw OpenAiDictionaryPolicy.Reject("request_limit");
        }

        var key = apiKeyAccessor();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 1024
            || key.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            throw OpenAiDictionaryPolicy.Reject("provider_not_configured");
        }

        var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri("https://api.openai.com/v1/" + operation));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new ByteArrayContent(body);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return request;
    }

    internal async Task<Reply> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (response.Content.Headers.ContentLength > OpenAiDictionaryPolicy.MaxResponseBytes)
        {
            throw OpenAiDictionaryPolicy.Reject("response_limit");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var count = await stream.ReadAsync(chunk, cancellationToken);
            if (count == 0)
            {
                break;
            }

            if (buffer.Length + count > OpenAiDictionaryPolicy.MaxResponseBytes)
            {
                throw OpenAiDictionaryPolicy.Reject("response_limit");
            }

            buffer.Write(chunk, 0, count);
        }

        var retryAfter = response.Headers.RetryAfter?.Delta;
        if (retryAfter is null && response.Headers.RetryAfter?.Date is not null)
        {
            retryAfter = response.Headers.RetryAfter.Date.Value - DateTimeOffset.UtcNow;
        }

        return new(response.StatusCode, buffer.ToArray(), retryAfter);
    }

    internal static JsonDocument Parse(byte[] body)
    {
        try
        {
            var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 16 });
            try
            {
                RejectDuplicates(document.RootElement);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw OpenAiDictionaryPolicy.Reject("invalid_provider_response");
                }

                return document;
            }
            catch
            {
                document.Dispose();
                throw;
            }
        }
        catch (JsonException)
        {
            throw OpenAiDictionaryPolicy.Reject("invalid_provider_json");
        }
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw OpenAiDictionaryPolicy.Reject("invalid_provider_json");
                }

                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RejectDuplicates(item);
            }
        }
    }

    public void Dispose() => client.Dispose();

    internal sealed record Reply(HttpStatusCode Status, byte[] Body, TimeSpan? RetryAfter);
}
