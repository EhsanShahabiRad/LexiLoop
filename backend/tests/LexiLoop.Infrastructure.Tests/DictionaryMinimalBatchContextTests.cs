using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryMinimalBatchContextTests
{
    [Fact]
    public void PronunciationCanOmitMeaningsWithoutBreakingOwnerBoundStageHandoff()
    {
        var batch = MinimalBatch();
        var before = batch.PronunciationRequest.ExistingData.GetRawText();
        new DictionaryAiIdentityStageBatchContract().Validate(batch);
        Assert.Equal(before, batch.PronunciationRequest.ExistingData.GetRawText());
        Assert.All(((DictionaryAiPronunciationRequest)batch.PronunciationRequest.LegacyRequest).ExistingData.Lexeme.Senses,
            sense => Assert.Null(sense.DefinitionText));
    }

    [Theory]
    [InlineData("wrong_reference")]
    [InlineData("missing_sense")]
    [InlineData("changed_meaning")]
    [InlineData("changed_lemma")]
    public void MinimalPayloadCannotHideWrongOwnershipOrChangedSemanticContent(string failure)
    {
        var batch = MinimalBatch();
        var legacy = (DictionaryAiPronunciationRequest)batch.PronunciationRequest.LegacyRequest;
        var owner = legacy.ExistingData.Lexeme;
        owner = failure switch
        {
            "wrong_reference" => owner with { Senses = owner.Senses.Select((sense, index) =>
                index == 0 ? sense with { Reference = "not_owned" } : sense).ToArray() },
            "missing_sense" => owner with { Senses = owner.Senses.Skip(1).ToArray() },
            "changed_meaning" => owner with { Senses = owner.Senses.Select((sense, index) =>
                index == 0 ? sense with { DefinitionText = "a different meaning", DefinitionLanguage = "en" } : sense).ToArray() },
            _ => owner with { Lemma = "another_lemma" }
        };
        var request = DictionaryAiIdentityStageRequest.Create(
            legacy with { ExistingData = legacy.ExistingData with { Lexeme = owner } },
            batch.PronunciationRequest.LexicalIdentity);
        Assert.Throws<DictionaryAiContractException>(() => new DictionaryAiIdentityStageBatchContract().Validate(
            batch with { PronunciationRequest = request }));
    }

    private static DictionaryAiIdentityStageBatch MinimalBatch()
    {
        var batch = IdentityTestData.IdentityBatch();
        var legacy = (DictionaryAiPronunciationRequest)batch.PronunciationRequest.LegacyRequest;
        legacy = legacy with { ExistingData = legacy.ExistingData with { Lexeme = legacy.ExistingData.Lexeme with
        {
            Senses = legacy.ExistingData.Lexeme.Senses.Select(sense =>
                new DictionaryAiComponentSense(sense.Reference, null, null, null, null, null)).ToArray()
        } } };
        return batch with { PronunciationRequest =
            DictionaryAiIdentityStageRequest.Create(legacy, batch.PronunciationRequest.LexicalIdentity) };
    }
}

