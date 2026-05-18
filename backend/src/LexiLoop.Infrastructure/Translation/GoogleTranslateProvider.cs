using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Dictionary;
using Microsoft.Extensions.Configuration;

namespace LexiLoop.Infrastructure.Translation;

public sealed class GoogleTranslateProvider(HttpClient httpClient, IConfiguration configuration) : ITranslationProvider
{
    private const string ProviderName = "google_translate";
    private const string DefaultEndpoint = "https://translation.googleapis.com/language/translate/v2";

    public async Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        CancellationToken cancellationToken = default)
    {
        var apiKey =
            configuration["GOOGLE_TRANSLATE_API_KEY"]
            ?? Environment.GetEnvironmentVariable("GOOGLE_TRANSLATE_API_KEY");

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new TranslationProviderException(
                "Google Translate is not configured. Set GOOGLE_TRANSLATE_API_KEY in backend/.env.");
        }

        var endpoint =
            configuration["GOOGLE_TRANSLATE_ENDPOINT"]
            ?? Environment.GetEnvironmentVariable("GOOGLE_TRANSLATE_ENDPOINT");
        var baseUri = string.IsNullOrWhiteSpace(endpoint) ? DefaultEndpoint : endpoint.Trim();
        var requestUri = $"{baseUri}?key={Uri.EscapeDataString(apiKey.Trim())}";

        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                requestUri,
                new GoogleTranslateRequest(
                    request.Text,
                    request.SourceLanguage,
                    request.TargetLanguage,
                    "text"),
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

                throw new TranslationProviderException(
                    $"Google Translate request failed with HTTP {(int)response.StatusCode}: {responseBody}");
            }

            var payload = await response.Content.ReadFromJsonAsync<GoogleTranslateResponse>(
                cancellationToken: cancellationToken);
            var translation = payload?.Data?.Translations?.FirstOrDefault()?.TranslatedText;

            if (string.IsNullOrWhiteSpace(translation))
            {
                throw new TranslationProviderException("Google Translate returned an empty translation.");
            }

            return new TranslationResult(
                WebUtility.HtmlDecode(translation),
                ProviderName);
        }
        catch (TranslationProviderException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new TranslationProviderException("Google Translate request failed.", exception);
        }
    }

    private sealed record GoogleTranslateRequest(
        [property: JsonPropertyName("q")] string Text,
        [property: JsonPropertyName("source")] string SourceLanguage,
        [property: JsonPropertyName("target")] string TargetLanguage,
        [property: JsonPropertyName("format")] string Format);

    private sealed record GoogleTranslateResponse(
        [property: JsonPropertyName("data")] GoogleTranslateData? Data);

    private sealed record GoogleTranslateData(
        [property: JsonPropertyName("translations")] IReadOnlyList<GoogleTranslateTranslation> Translations);

    private sealed record GoogleTranslateTranslation(
        [property: JsonPropertyName("translatedText")] string? TranslatedText);
}
