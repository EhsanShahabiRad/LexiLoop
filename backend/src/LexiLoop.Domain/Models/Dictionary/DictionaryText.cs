using System.Text;
using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

internal static class DictionaryText
{
    public static string Identity(string value, string paramName)
    {
        return DomainGuard.RequireText(value, paramName).Normalize(NormalizationForm.FormC);
    }

    public static string Search(string value, string paramName)
    {
        return Identity(value, paramName).ToLowerInvariant();
    }

    public static string? Optional(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim().Normalize(NormalizationForm.FormC);
    }

    public static string? OptionalIdentity(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : Identity(value, nameof(value));
    }
}
