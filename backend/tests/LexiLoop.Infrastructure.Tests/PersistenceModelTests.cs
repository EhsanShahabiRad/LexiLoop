using LexiLoop.Domain.Models.Collections;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using LexiLoop.Domain.Models.Learning;
using LexiLoop.Domain.Models.Users;
using LexiLoop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace LexiLoop.Infrastructure.Tests;

public sealed class PersistenceModelTests
{
    [Fact]
    public void DbContext_MapsExactlyTheThirtyOneDbmlTables()
    {
        using var dbContext = CreateDbContext();
        var mappedTables = dbContext.Model.GetEntityTypes()
            .Select(entityType => entityType.GetTableName())
            .Where(tableName => tableName is not null)
            .Select(tableName => tableName!)
            .ToHashSet(StringComparer.Ordinal);

        var expectedTables = new HashSet<string>(StringComparer.Ordinal)
        {
            "users",
            "languages",
            "user_language_pairs",
            "dictionary_sources",
            "parts_of_speech",
            "words",
            "word_lexemes",
            "word_senses",
            "word_sense_definitions",
            "sense_translations",
            "word_forms",
            "word_grammar_profiles",
            "example_sentences",
            "pronunciations",
            "lexical_relations",
            "dictionary_component_states",
            "dictionary_ai_work_items",
            "dictionary_correction_proposals",
            "dictionary_correction_proposal_revisions",
            "dictionary_correction_review_revisions",
            "dictionary_correction_review_events",
            "dictionary_query_operations",
            "dictionary_query_pages",
            "dictionary_query_candidates",
            "dictionary_query_jobs",
            "dictionary_query_attempts",
            "dictionary_query_results",
            "user_meanings",
            "collections",
            "collection_tags",
            "collection_items"
        };

        Assert.True(mappedTables.SetEquals(expectedTables));
        Assert.DoesNotContain("meanings", mappedTables);
        Assert.DoesNotContain("audio_assets", mappedTables);
    }

    [Fact]
    public void DbContext_MapsAllTwentyFourDbmlEnums()
    {
        using var dbContext = CreateDbContext();

        AssertEnumProperty<User>(dbContext, nameof(User.Role), typeof(UserRole));
        AssertEnumProperty<UserMeaning>(dbContext, nameof(UserMeaning.LearningStatus), typeof(LearningStatus));
        AssertEnumProperty<Collection>(dbContext, nameof(Collection.Kind), typeof(CollectionKind));
        AssertEnumProperty<WordLexeme>(dbContext, nameof(WordLexeme.EntryKind), typeof(LexicalEntryKind));
        AssertEnumProperty<DictionarySource>(dbContext, nameof(DictionarySource.Kind), typeof(DictionarySourceKind));
        AssertEnumProperty<LexicalRelation>(dbContext, nameof(LexicalRelation.ResolutionStatus), typeof(LexicalRelationResolutionStatus));
        AssertEnumProperty<DictionaryComponentState>(dbContext, nameof(DictionaryComponentState.ComponentType), typeof(DictionaryComponentType));
        AssertEnumProperty<DictionaryComponentState>(dbContext, nameof(DictionaryComponentState.CoverageStatus), typeof(DictionaryComponentCoverageStatus));
        AssertEnumProperty<DictionaryComponentState>(dbContext, nameof(DictionaryComponentState.ReviewStatus), typeof(DictionaryComponentReviewStatus));
        AssertEnumProperty<DictionaryAiWorkItem>(dbContext, nameof(DictionaryAiWorkItem.Stage), typeof(DictionaryAiStage));
        AssertEnumProperty<DictionaryAiWorkItem>(dbContext, nameof(DictionaryAiWorkItem.Status), typeof(DictionaryAiWorkStatus));
        AssertEnumProperty<DictionaryCorrectionProposal>(dbContext, nameof(DictionaryCorrectionProposal.OperationKind), typeof(DictionaryCorrectionOperationKind));
        AssertEnumProperty<DictionaryCorrectionProposal>(dbContext, nameof(DictionaryCorrectionProposal.Status), typeof(DictionaryCorrectionStatus));
        AssertEnumProperty<DictionaryCorrectionProposal>(dbContext, nameof(DictionaryCorrectionProposal.StaleReasonCode), typeof(DictionaryCorrectionStaleReason?));
        AssertEnumProperty<DictionaryCorrectionReviewRevision>(dbContext, nameof(DictionaryCorrectionReviewRevision.ActorKind), typeof(DictionaryCorrectionReviewerKind));
        AssertEnumProperty<DictionaryCorrectionReviewEvent>(dbContext, nameof(DictionaryCorrectionReviewEvent.Action), typeof(DictionaryCorrectionReviewAction));
        AssertEnumProperty<DictionaryQueryOperation>(dbContext, nameof(DictionaryQueryOperation.ExecutionState), typeof(DictionaryQueryExecutionState));
        AssertEnumProperty<DictionaryQueryOperation>(dbContext, nameof(DictionaryQueryOperation.DiscoveryState), typeof(DictionaryQueryDiscoveryState));
        AssertEnumProperty<DictionaryQueryPage>(dbContext, nameof(DictionaryQueryPage.State), typeof(DictionaryQueryPageState));
        AssertEnumProperty<DictionaryQueryCandidate>(dbContext, nameof(DictionaryQueryCandidate.State), typeof(DictionaryQueryCandidateState));
        AssertEnumProperty<DictionaryQueryJob>(dbContext, nameof(DictionaryQueryJob.Purpose), typeof(DictionaryQueryJobPurpose));
        AssertEnumProperty<DictionaryQueryJob>(dbContext, nameof(DictionaryQueryJob.State), typeof(DictionaryQueryJobState));
        AssertEnumProperty<DictionaryQueryAttempt>(dbContext, nameof(DictionaryQueryAttempt.RequestKind), typeof(DictionaryQueryRequestKind));
        AssertEnumProperty<DictionaryQueryAttempt>(dbContext, nameof(DictionaryQueryAttempt.State), typeof(DictionaryQueryAttemptState));
    }

    [Fact]
    public void DbContext_MapsLexemeOwnershipWithoutObsoleteColumns()
    {
        using var dbContext = CreateDbContext();

        AssertColumn<WordLexeme>(dbContext, nameof(WordLexeme.WordId), "word_id");
        AssertColumn<WordLexeme>(dbContext, nameof(WordLexeme.PartOfSpeechId), "part_of_speech_id");
        AssertColumn<WordLexeme>(dbContext, nameof(WordLexeme.EntryKind), "entry_kind");
        AssertColumn<WordSense>(dbContext, nameof(WordSense.WordLexemeId), "word_lexeme_id");
        AssertColumn<WordForm>(dbContext, nameof(WordForm.WordLexemeId), "word_lexeme_id");
        AssertColumn<WordGrammarProfile>(dbContext, nameof(WordGrammarProfile.WordLexemeId), "word_lexeme_id");
        AssertColumn<Pronunciation>(dbContext, nameof(Pronunciation.WordLexemeId), "word_lexeme_id");
        AssertColumn<Pronunciation>(dbContext, nameof(Pronunciation.WordFormId), "word_form_id");

        Assert.Null(dbContext.Model.FindEntityType(typeof(Word))!.FindProperty("EntryKind"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordSense))!.FindProperty("WordId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordSense))!.FindProperty("PartOfSpeechId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(Pronunciation))!.FindProperty("AudioAssetId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordGrammarProfile))!.FindProperty("PluralForm"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordGrammarProfile))!.FindProperty("Comparative"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordGrammarProfile))!.FindProperty("Superlative"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(SenseTranslation))!.FindProperty("Confidence"));

        foreach (var entityType in new[]
        {
            typeof(WordLexeme), typeof(WordSense), typeof(SenseTranslation), typeof(WordForm),
            typeof(WordGrammarProfile), typeof(ExampleSentence), typeof(Pronunciation), typeof(LexicalRelation)
        })
        {
            var mappedEntity = dbContext.Model.FindEntityType(entityType)!;
            Assert.Null(mappedEntity.FindProperty("ImportBatchId"));
            Assert.Null(mappedEntity.FindProperty("SourceEntryId"));
        }

        Assert.Null(dbContext.Model.FindEntityType(typeof(WordLexeme))!.FindProperty("SourceLexemeId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordSense))!.FindProperty("SourceSenseId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(SenseTranslation))!.FindProperty("SourceTranslationId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordForm))!.FindProperty("SourceFormId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(WordGrammarProfile))!.FindProperty("SourceProfileId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(ExampleSentence))!.FindProperty("SourceExampleId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(Pronunciation))!.FindProperty("SourcePronunciationId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(LexicalRelation))!.FindProperty("SourceRelationGroupId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(LexicalRelation))!.FindProperty("SourceRelationId"));
        Assert.Null(dbContext.Model.FindEntityType(typeof(LexicalRelation))!.FindProperty("SourceTargetIndex"));

        Assert.DoesNotContain(dbContext.Model.GetEntityTypes(), entityType => entityType.ClrType.Name.StartsWith("DictionaryImport", StringComparison.Ordinal));
    }

    [Fact]
    public void DbContext_ConfiguresAllDbmlUniqueIndexes()
    {
        using var dbContext = CreateDbContext();

        Assert.Equal(94, dbContext.Model.GetEntityTypes().Sum(entityType =>
            entityType.GetIndexes().Count() + entityType.GetKeys().Count(key => !key.IsPrimaryKey())));

        AssertUniqueIndex<User>(dbContext, nameof(User.FirebaseUid));
        AssertUniqueIndex<User>(dbContext, nameof(User.Email));
        AssertUniqueIndex<Language>(dbContext, nameof(Language.Code));
        AssertUniqueIndex<UserLanguagePair>(dbContext, nameof(UserLanguagePair.UserId), nameof(UserLanguagePair.SourceLanguageId), nameof(UserLanguagePair.TargetLanguageId));
        AssertUniqueIndex<DictionarySource>(dbContext, nameof(DictionarySource.Name), nameof(DictionarySource.Version));
        AssertUniqueIndex<PartOfSpeech>(dbContext, nameof(PartOfSpeech.Code));
        AssertUniqueIndex<Word>(dbContext, nameof(Word.LanguageId), nameof(Word.NormalizedText));
        AssertUniqueIndex<WordLexeme>(dbContext, nameof(WordLexeme.LexemeKey));
        AssertUniqueIndex<WordSense>(dbContext, nameof(WordSense.SenseKey));
        AssertUniqueIndex<SenseTranslation>(dbContext, nameof(SenseTranslation.SenseId), nameof(SenseTranslation.TargetLanguageId), nameof(SenseTranslation.NormalizedTranslationText));
        AssertUniqueIndex<WordGrammarProfile>(dbContext, nameof(WordGrammarProfile.WordLexemeId), nameof(WordGrammarProfile.ProfileType));
        AssertFilteredUniqueIndex<DictionaryComponentState>(
            dbContext,
            "\"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL",
            nameof(DictionaryComponentState.WordLexemeId),
            nameof(DictionaryComponentState.ComponentType));
        AssertFilteredUniqueIndex<DictionaryComponentState>(
            dbContext,
            "\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NULL",
            nameof(DictionaryComponentState.WordSenseId),
            nameof(DictionaryComponentState.ComponentType));
        AssertFilteredUniqueIndex<DictionaryComponentState>(
            dbContext,
            "\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL",
            nameof(DictionaryComponentState.WordSenseId),
            nameof(DictionaryComponentState.ReferenceLanguageId),
            nameof(DictionaryComponentState.ComponentType));
        AssertFilteredUniqueIndex<DictionaryAiWorkItem>(
            dbContext,
            "\"status\" IN ('pending', 'in_progress')",
            nameof(DictionaryAiWorkItem.OperationKey));
        AssertFilteredUniqueIndex<DictionaryCorrectionProposal>(dbContext, "\"status\" IN ('pending','approved')",
            nameof(DictionaryCorrectionProposal.WordLexemeId), nameof(DictionaryCorrectionProposal.ReferenceLanguageId),
            nameof(DictionaryCorrectionProposal.OperationKind));
        AssertUniqueIndex<DictionaryCorrectionProposalRevision>(dbContext,
            nameof(DictionaryCorrectionProposalRevision.ProposalId), nameof(DictionaryCorrectionProposalRevision.RevisionNumber));
        AssertUniqueIndex<DictionaryCorrectionProposalRevision>(dbContext, nameof(DictionaryCorrectionProposalRevision.CaptureId));
        AssertUniqueIndex<UserMeaning>(dbContext, nameof(UserMeaning.LanguagePairId), nameof(UserMeaning.SenseTranslationId));
        AssertUniqueIndex<Collection>(dbContext, nameof(Collection.LanguagePairId), nameof(Collection.NormalizedName));
        AssertUniqueIndex<CollectionTag>(dbContext, nameof(CollectionTag.CollectionId), nameof(CollectionTag.NormalizedName));
        AssertUniqueIndex<CollectionItem>(dbContext, nameof(CollectionItem.CollectionId), nameof(CollectionItem.UserMeaningId));
    }

    [Fact]
    public void DbContext_ConfiguresOnlyTheThirteenApprovedFilteredIndexes()
    {
        using var dbContext = CreateDbContext();

        var filteredIndexes = dbContext.Model.GetEntityTypes()
            .SelectMany(entityType => entityType.GetIndexes())
            .Where(index => index.GetFilter() is not null)
            .ToArray();

        Assert.Equal(13, filteredIndexes.Length);
        Assert.All(filteredIndexes, index => Assert.True(index.IsUnique));
    }

    [Fact]
    public void DbContext_MapsApprovedComponentAndWorkItemConstraints()
    {
        using var dbContext = CreateDbContext();
        var model = dbContext.GetService<IDesignTimeModel>().Model;

        var componentChecks = model.FindEntityType(typeof(DictionaryComponentState))!
            .GetCheckConstraints()
            .ToDictionary(check => check.Name, check => check.Sql, StringComparer.Ordinal);
        var workItemChecks = model.FindEntityType(typeof(DictionaryAiWorkItem))!
            .GetCheckConstraints()
            .ToDictionary(check => check.Name, check => check.Sql, StringComparer.Ordinal);

        Assert.Equal(3, componentChecks.Count);
        Assert.Contains("CK_dictionary_component_states_valid_scope", componentChecks.Keys);
        Assert.Equal(
            "\"content_revision\" > 0",
            componentChecks["CK_dictionary_component_states_content_revision_positive"]);
        Assert.Contains(
            "\"reviewed_revision\" <= \"content_revision\"",
            componentChecks["CK_dictionary_component_states_reviewed_revision_valid"]);
        Assert.Single(workItemChecks);
        Assert.Equal(
            "\"attempt_count\" >= 0",
            workItemChecks["CK_dictionary_ai_work_items_attempt_count_non_negative"]);
    }

    [Fact]
    public void DbContext_MapsAllEightyDbmlRelationships()
    {
        using var dbContext = CreateDbContext();

        Assert.Equal(84, dbContext.Model.GetEntityTypes().Sum(entityType => entityType.GetForeignKeys().Count()));
    }

    [Fact]
    public void DbContext_KeepsSearchFieldsNonUnique()
    {
        using var dbContext = CreateDbContext();

        AssertPropertyHasNoUniqueIndex<Word>(dbContext, nameof(Word.SearchText));
        AssertPropertyHasNoUniqueIndex<SenseTranslation>(dbContext, nameof(SenseTranslation.SearchTranslationText));
        AssertPropertyHasNoUniqueIndex<WordForm>(dbContext, nameof(WordForm.SearchText));
        AssertPropertyHasNoUniqueIndex<LexicalRelation>(dbContext, nameof(LexicalRelation.TargetSearchText));
    }

    [Fact]
    public void DbContext_MapsJsonAndUtcTypes()
    {
        using var dbContext = CreateDbContext();

        Assert.Equal("jsonb", FindProperty<WordLexeme>(dbContext, nameof(WordLexeme.FeaturesJson)).GetColumnType());
        Assert.Equal("jsonb", FindProperty<LexicalRelation>(dbContext, nameof(LexicalRelation.FeaturesJson)).GetColumnType());
        Assert.Equal("timestamp with time zone", FindProperty<Word>(dbContext, nameof(Word.CreatedAtUtc)).GetColumnType());
    }

    [Fact]
    public void DbContext_PreservesDictionarySourceProvenanceAndLocalRelationSenseOwnership()
    {
        using var dbContext = CreateDbContext();

        foreach (var entityType in new[]
        {
            typeof(WordLexeme), typeof(WordSense), typeof(SenseTranslation), typeof(WordForm),
            typeof(WordGrammarProfile), typeof(ExampleSentence), typeof(Pronunciation), typeof(LexicalRelation)
        })
        {
            var sourceId = dbContext.Model.FindEntityType(entityType)!.FindProperty("SourceId");
            Assert.NotNull(sourceId);
            Assert.Equal("source_id", sourceId.GetColumnName());
        }

        AssertColumn<WordLexeme>(dbContext, nameof(WordLexeme.SourceUrl), "source_url");
        AssertColumn<WordSense>(dbContext, nameof(WordSense.SourceUrl), "source_url");
        AssertColumn<LexicalRelation>(dbContext, nameof(LexicalRelation.SourceSenseId), "source_sense_id");

        var relationEntity = dbContext.Model.FindEntityType(typeof(LexicalRelation))!;
        Assert.Contains(relationEntity.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Single().Name == nameof(LexicalRelation.SourceSenseId)
            && foreignKey.PrincipalEntityType.ClrType == typeof(WordSense));
    }

    [Fact]
    public void DbContext_HasNoShadowForeignKeys()
    {
        using var dbContext = CreateDbContext();

        var shadowForeignKeys = dbContext.Model.GetEntityTypes()
            .SelectMany(entityType => entityType.GetForeignKeys())
            .Where(foreignKey => foreignKey.Properties.Any(property => property.IsShadowProperty()))
            .ToArray();

        Assert.Empty(shadowForeignKeys);
    }

    [Fact]
    public void DbContext_SeedsOnlyEnglishGermanAndRequiredPartsOfSpeech()
    {
        using var dbContext = CreateDbContext();
        var model = dbContext.GetService<IDesignTimeModel>().Model;
        var languages = model.FindEntityType(typeof(Language))!.GetSeedData().ToArray();
        var partsOfSpeech = model.FindEntityType(typeof(PartOfSpeech))!.GetSeedData().ToArray();

        Assert.Equal(["de", "en"], languages.Select(row => (string)row[nameof(Language.Code)]!).Order().ToArray());
        Assert.Equal(
            ["adjective", "adposition", "adverb", "function_word", "interjection", "noun", "numeral", "phrase", "pronoun", "verb"],
            partsOfSpeech.Select(row => (string)row[nameof(PartOfSpeech.Code)]!).Order().ToArray());

        foreach (var lexicalType in new[]
        {
            typeof(Word), typeof(WordLexeme), typeof(WordSense), typeof(SenseTranslation), typeof(WordForm),
            typeof(WordGrammarProfile), typeof(ExampleSentence), typeof(Pronunciation), typeof(LexicalRelation),
            typeof(DictionarySource), typeof(DictionaryComponentState), typeof(DictionaryAiWorkItem),
            typeof(DictionaryCorrectionProposal), typeof(DictionaryCorrectionProposalRevision)
        })
        {
            Assert.Empty(model.FindEntityType(lexicalType)!.GetSeedData());
        }
    }

    private static LexiLoopDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<LexiLoopDbContext>()
            .UseNpgsql("Host=localhost;Database=lexiloop_model_test;Username=test;Password=test")
            .Options;

        return new LexiLoopDbContext(options);
    }

    private static void AssertEnumProperty<TEntity>(DbContext dbContext, string propertyName, Type enumType)
    {
        var property = FindProperty<TEntity>(dbContext, propertyName);
        Assert.Equal(enumType, property.ClrType);
        Assert.NotNull(property.GetValueConverter());
    }

    private static void AssertUniqueIndex<TEntity>(DbContext dbContext, params string[] propertyNames)
    {
        Assert.Contains(dbContext.Model.FindEntityType(typeof(TEntity))!.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));
    }

    private static void AssertFilteredUniqueIndex<TEntity>(
        DbContext dbContext,
        string filter,
        params string[] propertyNames)
    {
        Assert.Contains(dbContext.Model.FindEntityType(typeof(TEntity))!.GetIndexes(), index =>
            index.IsUnique
            && index.GetFilter() == filter
            && index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));
    }

    private static void AssertPropertyHasNoUniqueIndex<TEntity>(DbContext dbContext, string propertyName)
    {
        Assert.DoesNotContain(dbContext.Model.FindEntityType(typeof(TEntity))!.GetIndexes(), index =>
            index.IsUnique && index.Properties.Any(property => property.Name == propertyName));
    }

    private static void AssertColumn<TEntity>(DbContext dbContext, string propertyName, string columnName)
    {
        Assert.Equal(columnName, FindProperty<TEntity>(dbContext, propertyName).GetColumnName());
    }

    private static IProperty FindProperty<TEntity>(DbContext dbContext, string propertyName)
    {
        return dbContext.Model.FindEntityType(typeof(TEntity))!.FindProperty(propertyName)!;
    }
}
