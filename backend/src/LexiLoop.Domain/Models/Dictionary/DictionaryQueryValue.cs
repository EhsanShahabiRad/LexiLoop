using System.Text;
using System.Text.Json;

namespace LexiLoop.Domain.Models.Dictionary;

internal static class DictionaryQueryValue
{
    internal static readonly HashSet<string> PartsOfSpeech =
        ["adjective", "adverb", "interjection", "numeral", "pronoun", "noun", "verb", "adposition", "function_word", "phrase"];

    private static readonly HashSet<string> Reasons =
        ["invalid_input", "unsupported_profile", "unsupported_identity", "ambiguous_canonical_identity", "invalid_candidate", "invalid_references", "invalid_provider_json", "provider_refusal", "provider_unavailable", "provider_suspended", "persistence_unavailable", "context_limit", "context_changed", "not_query_bound", "work_not_owned", "lease_expired", "candidate_limit", "page_limit", "queue_capacity", "retention_capacity", "rate_limit", "deadline_exceeded", "cancelled", "no_supported_result", "correction_required", "pending_review", "chain_budget_limit", "job_cost_limit", "run_cost_limit", "usage_mismatch", "unknown_billing", "non_advancing_page", "cursor_invalid", "allocation_inactive"];

    internal static string Identity(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var normalized = value.Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length is < 1 or > 256 || normalized.Any(char.IsControl)
            || new UTF8Encoding(false, true).GetByteCount(normalized) > 1024)
            throw new ArgumentException("A bounded normalized identity is required.", nameof(value));
        return normalized;
    }

    internal static string Ascii(string value, int maximum)
    {
        if (string.IsNullOrEmpty(value) || value.Length > maximum || value.Any(character => character is < (char)1 or > (char)127))
            throw new ArgumentException("A bounded ASCII identifier is required.", nameof(value));
        return value;
    }

    internal static string JsonObject(string value, int maximum)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (new UTF8Encoding(false, true).GetByteCount(value) > maximum)
            throw new ArgumentException("Context exceeds its UTF-8 bound.", nameof(value));
        using var document = JsonDocument.Parse(value, new JsonDocumentOptions { MaxDepth = 16 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("An object context is required.", nameof(value));
        return value;
    }

    internal static string? Reason(string? value)
    {
        if (value is not null && !Reasons.Contains(value))
            throw new ArgumentException("An allowlisted safe reason is required.", nameof(value));
        return value;
    }
}
