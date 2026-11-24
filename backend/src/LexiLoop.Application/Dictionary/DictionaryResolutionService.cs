using System.Text.RegularExpressions;
using LexiLoop.Application.Common.Exceptions;
using LexiLoop.Application.Common.Interfaces;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Application.Dictionary;

public sealed class DictionaryResolutionService : IDictionaryResolutionService
{
    private readonly IDictionaryResolutionStore store;
    private readonly IDateTimeProvider clock;
    private readonly DictionaryResolutionPolicy policy;
    private readonly IDictionaryAiResolutionFallback? fallback;
    private readonly IDictionaryCoreCoverageScheduler? coverage;

    public DictionaryResolutionService(
        IDictionaryResolutionStore store,
        IDateTimeProvider clock,
        DictionaryResolutionPolicy policy,
        IDictionaryAiResolutionFallback? fallback = null,
        IDictionaryCoreCoverageScheduler? coverage = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(policy);
        if (policy.MaxQueryLength <= 0 || !IsCode(policy.GermanVerbProfileVersion, 64))
        {
            throw new ArgumentOutOfRangeException(nameof(policy));
        }

        this.store = store;
        this.clock = clock;
        this.policy = policy;
        this.fallback = fallback;
        this.coverage = coverage;
    }

    public async Task<DictionaryResolutionResultDto> ResolveAsync(
        DictionaryResolutionRequest? request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = Normalize(request);
        if (normalized is null)
        {
            return DictionaryResolutionResultDto.Empty(null, "invalid_input");
        }

        var utcNow = clock.UtcNow;
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new InvalidOperationException("The dictionary clock must provide UTC.");
        }

        try
        {
            var matches = await store.FindAsync(new(normalized.Text, normalized.QueryLanguage,
                normalized.LearningLanguage, normalized.ReferenceLanguage,
                policy.GermanVerbProfileVersion, utcNow), cancellationToken);
            ValidateCanonicalMatches(normalized, matches);
            if (matches.Count == 0 && fallback is not null)
            {
                var generated = await fallback.ResolveAsync(normalized, cancellationToken);
                ValidateCanonicalMatches(normalized, generated.Matches);
                await ScheduleCoverageAsync(normalized, generated.Matches, cancellationToken);
                return generated;
            }
            await ScheduleCoverageAsync(normalized, matches, cancellationToken);
            return new(normalized.Text, normalized.QueryLanguage, normalized.LearningLanguage,
                normalized.ReferenceLanguage, matches.Count == 0 ? "not_found" : "resolved", matches);
        }
        catch (ApplicationValidationException)
        {
            return DictionaryResolutionResultDto.Empty(normalized, "invalid_input");
        }
        catch (DictionaryResolutionUnavailableException)
        {
            return DictionaryResolutionResultDto.Empty(normalized, "unavailable");
        }
    }

    private async Task ScheduleCoverageAsync(DictionaryResolutionRequest request,
        IReadOnlyList<DictionaryResolutionMatchDto> matches, CancellationToken token)
    {
        if (coverage is null || matches.Count == 0)
        {
            return;
        }

        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token);
        bounded.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            await coverage.ScheduleAsync(request, matches, bounded.Token)
                .WaitAsync(TimeSpan.FromSeconds(2), token);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
        }
    }

    private DictionaryResolutionRequest? Normalize(DictionaryResolutionRequest? request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Text)
            || request.Text.Length > policy.MaxQueryLength || request.Text.Any(char.IsControl))
        {
            return null;
        }

        var queryLanguage = request.QueryLanguage?.Trim().ToLowerInvariant();
        var learningLanguage = request.LearningLanguage?.Trim().ToLowerInvariant();
        var referenceLanguage = request.ReferenceLanguage?.Trim().ToLowerInvariant();
        if (!IsCode(queryLanguage, 16) || !IsCode(learningLanguage, 16) || !IsCode(referenceLanguage, 16)
            || learningLanguage == referenceLanguage
            || (queryLanguage != learningLanguage && queryLanguage != referenceLanguage))
        {
            return null;
        }

        try
        {
            var text = Word.Normalize(request.Text);
            return text.Length <= policy.MaxQueryLength
                ? new(text, queryLanguage!, learningLanguage!, referenceLanguage!)
                : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static void ValidateCanonicalMatches(
        DictionaryResolutionRequest request,
        IReadOnlyList<DictionaryResolutionMatchDto> matches)
    {
        if (matches is null || matches.Any(match => match is null || match.Word is null
            || match.Word.Id == Guid.Empty || match.MatchedText != request.Text
            || (request.QueryLanguage == request.ReferenceLanguage
                ? match.MatchType != "reference_translation"
                : match.MatchType is not ("headword" or "inflected_form"))
            || match.Word.LanguageCode != request.LearningLanguage || string.IsNullOrWhiteSpace(match.Word.Text)
            || match.Lexeme is null || match.Lexeme.Id == Guid.Empty || string.IsNullOrWhiteSpace(match.Lexeme.PartOfSpeechCode)
            || match.Lexeme.Senses is null || match.Lexeme.Senses.Count == 0
            || match.Lexeme.Senses.Any(sense => sense is null || sense.Translations is null
                || sense.Translations.Count == 0 || sense.Translations.Any(translation => translation is null
                    || translation.TargetLanguageCode != request.ReferenceLanguage
                    || string.IsNullOrWhiteSpace(translation.TranslationText)))))
        {
            throw new InvalidOperationException("The canonical resolution result violates ownership or usability.");
        }

        if (matches.Select(match => match.Lexeme.Id).Distinct().Count() != matches.Count)
        {
            throw new InvalidOperationException("The canonical resolution result contains duplicate lexemes.");
        }
    }

    private static bool IsCode(string? value, int maxLength) =>
        value is { Length: > 0 } && value.Length <= maxLength
        && Regex.IsMatch(value, "\\A[a-zA-Z][a-zA-Z0-9_.-]*\\z", RegexOptions.CultureInvariant);
}
