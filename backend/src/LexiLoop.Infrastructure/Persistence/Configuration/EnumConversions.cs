using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Domain.Models.Users;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

internal static class EnumConversions
{
    public static readonly ValueConverter<UserRole, string> UserRoleConverter = new(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<UserRole>(value, ignoreCase: true));

    public static readonly ValueConverter<LearningStatus, string> LearningStatusConverter = new(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<LearningStatus>(value, ignoreCase: true));

    public static readonly ValueConverter<CollectionKind, string> CollectionKindConverter = new(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<CollectionKind>(value, ignoreCase: true));

    public static readonly ValueConverter<LexicalEntryKind, string> LexicalEntryKindConverter = new(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<LexicalEntryKind>(value, ignoreCase: true));

    public static readonly ValueConverter<DictionarySourceKind, string> DictionarySourceKindConverter = new(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<DictionarySourceKind>(value, ignoreCase: true));

    public static readonly ValueConverter<DictionaryImportStatus, string> DictionaryImportStatusConverter = new(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<DictionaryImportStatus>(value, ignoreCase: true));
}
