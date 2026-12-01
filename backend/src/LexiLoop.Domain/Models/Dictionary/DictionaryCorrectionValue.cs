using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LexiLoop.Domain.Models.Dictionary;

internal static class DictionaryCorrectionValue
{
    internal static string JsonObject(string value, int maximumBytes)
    {
        if (string.IsNullOrWhiteSpace(value) || Encoding.UTF8.GetByteCount(value) > maximumBytes)
            throw new ArgumentException("Correction JSON exceeds its bound.");
        using var document = JsonDocument.Parse(value, new JsonDocumentOptions { MaxDepth = 16 });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("A correction JSON object is required.");
        return value;
    }

    internal static string Identifier(string value, bool model = false, bool provider = false)
    {
        var pattern = model ? "\\A[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}\\z"
            : provider ? "\\A[A-Za-z][A-Za-z0-9_.-]{0,63}\\z"
            : "\\A[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\\z";
        if (value is null || !Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant))
            throw new ArgumentException("A bounded safe correction identifier is required.");
        return value;
    }
}
