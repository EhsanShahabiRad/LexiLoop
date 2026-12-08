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

    public static readonly ValueConverter<LexicalRelationResolutionStatus, string> LexicalRelationResolutionStatusConverter = new(
        value => ToSnakeCase(value),
        value => ParseLexicalRelationResolutionStatus(value));

    public static readonly ValueConverter<DictionaryComponentType, string> DictionaryComponentTypeConverter = new(
        value => ToSnakeCase(value),
        value => ParseDictionaryComponentType(value));

    public static readonly ValueConverter<DictionaryComponentCoverageStatus, string> DictionaryComponentCoverageStatusConverter = new(
        value => ToSnakeCase(value),
        value => ParseDictionaryComponentCoverageStatus(value));

    public static readonly ValueConverter<DictionaryComponentReviewStatus, string> DictionaryComponentReviewStatusConverter = new(
        value => ToSnakeCase(value),
        value => ParseDictionaryComponentReviewStatus(value));

    public static readonly ValueConverter<DictionaryAiStage, string> DictionaryAiStageConverter = new(
        value => ToSnakeCase(value),
        value => ParseDictionaryAiStage(value));

    public static readonly ValueConverter<DictionaryAiWorkStatus, string> DictionaryAiWorkStatusConverter = new(
        value => ToSnakeCase(value),
        value => ParseDictionaryAiWorkStatus(value));

    private static string ToSnakeCase(LexicalRelationResolutionStatus value)
    {
        return value switch
        {
            LexicalRelationResolutionStatus.NotFound => "not_found",
            LexicalRelationResolutionStatus.NotApplicable => "not_applicable",
            _ => value.ToString().ToLowerInvariant()
        };
    }

    private static LexicalRelationResolutionStatus ParseLexicalRelationResolutionStatus(string value)
    {
        return value switch
        {
            "not_found" => LexicalRelationResolutionStatus.NotFound,
            "not_applicable" => LexicalRelationResolutionStatus.NotApplicable,
            _ => Enum.Parse<LexicalRelationResolutionStatus>(value, ignoreCase: true)
        };
    }

    private static string ToSnakeCase(DictionaryComponentType value)
    {
        return value switch
        {
            DictionaryComponentType.SenseInventory => "sense_inventory",
            DictionaryComponentType.GrammarMorphology => "grammar_morphology",
            DictionaryComponentType.LexicalRelations => "lexical_relations",
            DictionaryComponentType.SenseDetails => "sense_details",
            DictionaryComponentType.SenseDefinitions => "sense_definitions",
            _ => value.ToString().ToLowerInvariant()
        };
    }

    private static DictionaryComponentType ParseDictionaryComponentType(string value)
    {
        return value switch
        {
            "sense_inventory" => DictionaryComponentType.SenseInventory,
            "grammar_morphology" => DictionaryComponentType.GrammarMorphology,
            "lexical_relations" => DictionaryComponentType.LexicalRelations,
            "sense_details" => DictionaryComponentType.SenseDetails,
            "sense_definitions" => DictionaryComponentType.SenseDefinitions,
            _ => Enum.Parse<DictionaryComponentType>(value, ignoreCase: true)
        };
    }

    private static string ToSnakeCase(DictionaryComponentCoverageStatus value)
    {
        return value == DictionaryComponentCoverageStatus.NotApplicable
            ? "not_applicable"
            : value.ToString().ToLowerInvariant();
    }

    private static DictionaryComponentCoverageStatus ParseDictionaryComponentCoverageStatus(string value)
    {
        return value == "not_applicable"
            ? DictionaryComponentCoverageStatus.NotApplicable
            : Enum.Parse<DictionaryComponentCoverageStatus>(value, ignoreCase: true);
    }

    private static string ToSnakeCase(DictionaryComponentReviewStatus value)
    {
        return value switch
        {
            DictionaryComponentReviewStatus.AiReviewed => "ai_reviewed",
            DictionaryComponentReviewStatus.HumanVerified => "human_verified",
            DictionaryComponentReviewStatus.NeedsReview => "needs_review",
            _ => value.ToString().ToLowerInvariant()
        };
    }

    private static DictionaryComponentReviewStatus ParseDictionaryComponentReviewStatus(string value)
    {
        return value switch
        {
            "ai_reviewed" => DictionaryComponentReviewStatus.AiReviewed,
            "human_verified" => DictionaryComponentReviewStatus.HumanVerified,
            "needs_review" => DictionaryComponentReviewStatus.NeedsReview,
            _ => Enum.Parse<DictionaryComponentReviewStatus>(value, ignoreCase: true)
        };
    }

    private static string ToSnakeCase(DictionaryAiStage value)
    {
        return value switch
        {
            DictionaryAiStage.QueryResolution => "query_resolution",
            DictionaryAiStage.SenseInventory => "sense_inventory",
            DictionaryAiStage.TranslationCompletion => "translation_completion",
            DictionaryAiStage.GrammarMorphology => "grammar_morphology",
            DictionaryAiStage.LexicalRelations => "lexical_relations",
            _ => value.ToString().ToLowerInvariant()
        };
    }

    private static DictionaryAiStage ParseDictionaryAiStage(string value)
    {
        return value switch
        {
            "query_resolution" => DictionaryAiStage.QueryResolution,
            "sense_inventory" => DictionaryAiStage.SenseInventory,
            "translation_completion" => DictionaryAiStage.TranslationCompletion,
            "grammar_morphology" => DictionaryAiStage.GrammarMorphology,
            "lexical_relations" => DictionaryAiStage.LexicalRelations,
            _ => Enum.Parse<DictionaryAiStage>(value, ignoreCase: true)
        };
    }

    private static string ToSnakeCase(DictionaryAiWorkStatus value)
    {
        return value == DictionaryAiWorkStatus.InProgress
            ? "in_progress"
            : value.ToString().ToLowerInvariant();
    }

    private static DictionaryAiWorkStatus ParseDictionaryAiWorkStatus(string value)
    {
        return value == "in_progress"
            ? DictionaryAiWorkStatus.InProgress
            : Enum.Parse<DictionaryAiWorkStatus>(value, ignoreCase: true);
    }
}
