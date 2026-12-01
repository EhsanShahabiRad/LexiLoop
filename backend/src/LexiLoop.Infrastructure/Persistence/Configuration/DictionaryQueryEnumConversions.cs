using System.Text.Json;
using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

internal static class DictionaryQueryEnumConversions
{
    internal static readonly ValueConverter<DictionaryQueryExecutionState, string> ExecutionState = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryExecutionState>(value));

    internal static readonly ValueConverter<DictionaryQueryDiscoveryState, string> DiscoveryState = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryDiscoveryState>(value));

    internal static readonly ValueConverter<DictionaryQueryPageState, string> PageState = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryPageState>(value));

    internal static readonly ValueConverter<DictionaryQueryCandidateState, string> CandidateState = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryCandidateState>(value));

    internal static readonly ValueConverter<DictionaryQueryJobPurpose, string> JobPurpose = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryJobPurpose>(value));

    internal static readonly ValueConverter<DictionaryQueryJobState, string> JobState = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryJobState>(value));

    internal static readonly ValueConverter<DictionaryQueryRequestKind, string> RequestKind = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryRequestKind>(value));

    internal static readonly ValueConverter<DictionaryQueryAttemptState, string> AttemptState = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryQueryAttemptState>(value));

    internal static readonly ValueConverter<LexicalEntryKind, string> LexicalEntryKind = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<LexicalEntryKind>(value));

    internal static readonly ValueConverter<DictionaryAiStage, string> DictionaryAiStage = new(
        value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
        value => Parse<DictionaryAiStage>(value));

    private static TEnum Parse<TEnum>(string value) where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Single(candidate =>
            JsonNamingPolicy.SnakeCaseLower.ConvertName(candidate.ToString()) == value);
}
