using System.Text.Json;
using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

internal static class DictionaryCorrectionEnumConversions
{
    internal static readonly ValueConverter<DictionaryCorrectionReviewerKind, string> ReviewerKind = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryCorrectionReviewerKind>(value));
    internal static readonly ValueConverter<DictionaryCorrectionReviewAction, string> ReviewAction = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryCorrectionReviewAction>(value));
    internal static readonly ValueConverter<DictionaryCorrectionOperationKind, string> OperationKind = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryCorrectionOperationKind>(value));
    internal static readonly ValueConverter<DictionaryCorrectionStatus, string> Status = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryCorrectionStatus>(value));
    internal static readonly ValueConverter<DictionaryCorrectionStaleReason, string> StaleReason = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryCorrectionStaleReason>(value));

    private static TEnum Parse<TEnum>(string value) where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Single(candidate =>
            JsonNamingPolicy.SnakeCaseLower.ConvertName(candidate.ToString()) == value);
}
