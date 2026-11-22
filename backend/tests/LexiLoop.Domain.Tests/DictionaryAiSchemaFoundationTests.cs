using LexiLoop.Domain.Models.Dictionary;

namespace LexiLoop.Domain.Tests;

public sealed class DictionaryAiSchemaFoundationTests
{
    [Fact]
    public void ComponentState_EnforcesApprovedScopeShapes()
    {
        var word = new Word("gehen", Guid.NewGuid());
        var lexeme = word.AddLexeme();
        var sense = lexeme.AddSense(definitionText: "move on foot");
        var referenceLanguageId = Guid.NewGuid();

        var inventory = lexeme.AddComponentState(
            DictionaryComponentType.SenseInventory,
            DictionaryComponentCoverageStatus.Partial,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1");
        var translations = lexeme.AddComponentState(
            DictionaryComponentType.Translations,
            DictionaryComponentCoverageStatus.Partial,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1",
            sense,
            referenceLanguageId);
        var relations = lexeme.AddComponentState(
            DictionaryComponentType.LexicalRelations,
            DictionaryComponentCoverageStatus.Missing,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1",
            sense);

        Assert.Null(inventory.WordSenseId);
        Assert.Null(inventory.ReferenceLanguageId);
        Assert.Equal(sense.Id, translations.WordSenseId);
        Assert.Equal(referenceLanguageId, translations.ReferenceLanguageId);
        Assert.Equal(sense.Id, relations.WordSenseId);
        Assert.Null(relations.ReferenceLanguageId);
        Assert.Equal(3, lexeme.ComponentStates.Count);

        Assert.Throws<ArgumentException>(() => lexeme.AddComponentState(
            DictionaryComponentType.Translations,
            DictionaryComponentCoverageStatus.Missing,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1"));
        Assert.Throws<ArgumentException>(() => lexeme.AddComponentState(
            DictionaryComponentType.SenseInventory,
            DictionaryComponentCoverageStatus.Partial,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1",
            sense));
    }

    [Fact]
    public void ComponentState_RejectsInvalidOwnershipAndRevisions()
    {
        var word = new Word("gehen", Guid.NewGuid());
        var lexeme = word.AddLexeme();
        var unrelatedLexeme = new Word("laufen", word.LanguageId).AddLexeme();
        var unrelatedSense = unrelatedLexeme.AddSense();

        Assert.Throws<ArgumentException>(() => lexeme.AddComponentState(
            DictionaryComponentType.Examples,
            DictionaryComponentCoverageStatus.Missing,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1",
            unrelatedSense,
            Guid.NewGuid()));
        Assert.Throws<ArgumentOutOfRangeException>(() => lexeme.AddComponentState(
            DictionaryComponentType.GrammarMorphology,
            DictionaryComponentCoverageStatus.Partial,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1",
            contentRevision: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => lexeme.AddComponentState(
            DictionaryComponentType.Pronunciations,
            DictionaryComponentCoverageStatus.Partial,
            DictionaryComponentReviewStatus.AiReviewed,
            "verb-v1",
            contentRevision: 2,
            reviewedRevision: 3));
    }

    [Fact]
    public void AiWorkItem_SeparatesQueryAndComponentScopes()
    {
        var learningLanguageId = Guid.NewGuid();
        var referenceLanguageId = Guid.NewGuid();
        var word = new Word("gehen", learningLanguageId);
        var lexeme = word.AddLexeme();
        var state = lexeme.AddComponentState(
            DictionaryComponentType.GrammarMorphology,
            DictionaryComponentCoverageStatus.Partial,
            DictionaryComponentReviewStatus.Unreviewed,
            "legacy-import-v1");

        var queryWork = DictionaryAiWorkItem.CreateQueryResolution(
            "query:de:en:going",
            learningLanguageId,
            referenceLanguageId,
            referenceLanguageId,
            " Going ",
            "lexiloop-ai-query-v1");
        var componentWork = DictionaryAiWorkItem.CreateComponentWork(
            "component:grammar:gehen:1",
            DictionaryAiStage.GrammarMorphology,
            state,
            learningLanguageId,
            referenceLanguageId,
            requestedContentRevision: 1,
            schemaVersion: "lexiloop-ai-grammar-v1",
            completenessProfileVersion: "verb-v1");

        Assert.Equal(DictionaryAiWorkStatus.Pending, queryWork.Status);
        Assert.Equal("going", queryWork.NormalizedQueryText);
        Assert.Null(queryWork.ComponentStateId);
        Assert.Equal(state.Id, componentWork.ComponentStateId);
        Assert.Null(componentWork.QueryLanguageId);
        Assert.Equal(0, componentWork.AttemptCount);

        Assert.Throws<ArgumentException>(() => DictionaryAiWorkItem.CreateQueryResolution(
            "query:invalid",
            learningLanguageId,
            referenceLanguageId,
            Guid.NewGuid(),
            "gehen",
            "lexiloop-ai-query-v1"));
        Assert.Throws<ArgumentException>(() => DictionaryAiWorkItem.CreateComponentWork(
            "component:invalid",
            DictionaryAiStage.QueryResolution,
            state,
            learningLanguageId,
            referenceLanguageId,
            requestedContentRevision: 1,
            schemaVersion: "lexiloop-ai-query-v1"));
        Assert.Throws<ArgumentException>(() => DictionaryAiWorkItem.CreateComponentWork(
            "component:mismatched-stage",
            DictionaryAiStage.TranslationCompletion,
            state,
            learningLanguageId,
            referenceLanguageId,
            requestedContentRevision: 1,
            schemaVersion: "lexiloop-ai-translation-v1"));
    }
}
