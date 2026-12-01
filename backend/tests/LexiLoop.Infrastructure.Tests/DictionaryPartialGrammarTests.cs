using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryPartialGrammarTests
{
    [Theory]
    [InlineData("sah", null, "preterite", null, null)]
    [InlineData("gesehene", null, null, null, "plural")]
    [InlineData("sieht", "indicative", "present", "third", null)]
    [InlineData("haben gesehen", "indicative", "perfect", "first", "plural")]
    public void ExistingPartialOrCompoundFormsRemainContextWithoutFabricatingMissingValues(
        string text, string? mood, string? tense, string? person, string? number)
    {
        var form = new DictionaryAiAtomicForm(text, "imported_form", mood, tense, person, number);
        var request = Request(form);
        Contract().ValidateRequest(request);
        Assert.Same(form, request.ExistingData.Forms.Single().Form);
        Assert.Equal(mood, form.Mood);
        Assert.Equal(tense, form.Tense);
        Assert.Equal(person, form.Person);
        Assert.Equal(number, form.Number);
    }

    [Theory]
    [InlineData("indicative", "wuerde_present", null, null)]
    [InlineData("imperative", "preterite", null, null)]
    [InlineData("indicative", "present", "formal", null)]
    [InlineData("imperative", null, "first", "singular")]
    public void ContradictoryExistingEvidenceCanBeReviewedButCannotBeAcceptedAsCorrect(
        string? mood, string? tense, string? person, string? number)
    {
        var request = Request(new("strafe", "imported_form", mood, tense, person, number));
        Contract().ValidateRequest(request);
        var accepted = new DictionaryAiGrammarResult(request.SchemaVersion, request.Stage, "completed",
            new(["form_1"], [], [], new([], [], [], [])), [], null);
        Assert.Equal("correction_required", Assert.Throws<DictionaryAiContractException>(() =>
            Contract().ValidateResult(request, accepted)).ReasonCode);
        Contract().ValidateResult(request, accepted with
        {
            Data = accepted.Data! with { AcceptedFormRefs = [] },
            CorrectionProposals = [new("form_1", "grammar_mismatch", null, null)]
        });
    }

    [Fact]
    public void UnknownWireVocabularyRemainsInvalid() =>
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateRequest(
            Request(new("sah", "imported_form", "invented_mood", null, null, null))));

    [Theory]
    [InlineData("sah", null, "preterite", null, null)]
    [InlineData("gesehene", null, null, null, "plural")]
    [InlineData("haben gesehen", "indicative", "perfect", "first", "plural")]
    public void GeneratedAtomicFormsStillRequireCompleteSupportedSlotsAndAtomicText(
        string text, string? mood, string? tense, string? person, string? number)
    {
        var request = Request(new("sehen", "infinitive", null, null, null, null));
        var result = new DictionaryAiGrammarResult(request.SchemaVersion, request.Stage, "completed",
            new(["form_1"], [], [new(text, "new_form", mood, tense, person, number)],
                new([], [], [], [])), [], null);
        Assert.Throws<DictionaryAiContractException>(() => Contract().ValidateResult(request, result));
    }

    private static DictionaryAiGrammarContract Contract() =>
        new(new(4096, 64, 256, 32, 128, 8, 8, 16, 262144), ["de", "en"], ["verb"]);

    private static DictionaryAiGrammarRequest Request(DictionaryAiAtomicForm form) =>
        new("sehen", "de", "de", "en", "de-verb-v1",
            new(new("owner_1", "sehen", "verb", "word",
                [new("sense_1", null, null, null, null, null)]),
                [new("form_1", form)], []));
}

