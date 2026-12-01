using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryHistoricalIdentityAccountingTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly DictionaryAiLexicalIdentity Simple = new(DictionaryAiLexicalIdentity.Profile, "simple");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SettledSpendKeepsItsChainAfterTheJobAndCandidateFail(bool blocked)
    {
        var fixture = Fixture(candidateBacked: true);
        var before = Read(fixture, true);
        var attempt = new DictionaryQueryAttempt(fixture.Root.Id, fixture.Job.Id,
            DictionaryQueryRequestKind.Generation, 1, Guid.NewGuid(), 10, 100, 0.01m, "test-model", "test-rate", fixture.Now);
        attempt.Dispatch(fixture.Now);
        attempt.SettleGeneration(10, 20, 0, 0.001m, fixture.Now);
        fixture.Candidate.Fail("pending_review", blocked, fixture.Now);
        fixture.Job.Finish(fixture.Now, "pending_review");

        Assert.Equal(before, Read(fixture, true));
        Assert.Equal(ExpectedChain(), before);
        Assert.Equal(DictionaryQueryAttemptState.Settled, attempt.State);
        Assert.Equal(0.001m, attempt.ActualUsd);
        Assert.Equal(0.01m, attempt.ReservedUsd);
        Assert.Equal(10, attempt.ActualInputTokens);
        Assert.Equal(20, attempt.ActualOutputTokens);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnerOnlyAndOptionalHistoryUseRecordedIdentityWithoutALiveOwner(bool optional)
    {
        var fixture = Fixture(candidateBacked: false, optional: optional);
        fixture.Job.Finish(fixture.Now, "context_changed");
        fixture.Candidate.Fail("pending_review", true, fixture.Now);
        Assert.Equal(ExpectedChain(), Read(fixture, true));
    }

    [Fact]
    public void InheritedProofDoesNotRequireTheSourceCandidateOrItsCurrentFreshness()
    {
        var fixture = Fixture(candidateBacked: false);
        var node = JsonNode.Parse(fixture.Job.ContextJson!)!;
        node["binding"]!["candidateId"] = Guid.NewGuid();
        SetContext(fixture.Job, node.ToJsonString());
        Assert.Equal(ExpectedChain(), Read(fixture, true));
    }

    [Fact]
    public void UnpaidOwnerIntentWithoutContextHasNoHistoricalChain()
    {
        var fixture = Fixture(candidateBacked: false, acquired: false);
        Assert.Null(Read(fixture, false));
    }

    [Fact]
    public void PendingCandidateIdentityKeepsLateDiscoveryAttributionEvenAfterFailure()
    {
        var fixture = Fixture(candidateBacked: true, acquired: false);
        fixture.Candidate.Fail("invalid_candidate", false, fixture.Now);
        Assert.Equal(ExpectedChain(), Read(fixture, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChargeableHistoryWithoutContextCannotDisappear(bool candidateBacked)
    {
        var fixture = Fixture(candidateBacked, acquired: false);
        Assert.Equal("usage_mismatch", Assert.Throws<DictionaryAiProviderException>(() => Read(fixture, true)).ReasonCode);
    }

    [Theory]
    [InlineData("invalid_json")]
    [InlineData("missing_identity")]
    [InlineData("identity_conflict")]
    [InlineData("wrong_owner")]
    [InlineData("wrong_lemma")]
    public void MalformedChargedBindingsFailClosed(string failure)
    {
        var fixture = Fixture(candidateBacked: true);
        var node = JsonNode.Parse(fixture.Job.ContextJson!)!;
        if (failure == "missing_identity") node["binding"]!.AsObject().Remove("expectedLexicalIdentity");
        if (failure == "identity_conflict") node["binding"]!["expectedLexicalIdentity"]!["variantCode"] = "separable_prefix_stress";
        if (failure == "wrong_owner") node["binding"]!["wordLexemeId"] = Guid.NewGuid();
        if (failure == "wrong_lemma") node["request"]!["existingData"]!["lemma"] = "gehen";
        SetContext(fixture.Job, failure == "invalid_json" ? "{" : node.ToJsonString());
        Assert.Equal("usage_mismatch", Assert.Throws<DictionaryAiProviderException>(() => Read(fixture, true)).ReasonCode);
    }

    private static string ExpectedChain() => JsonSerializer.Serialize(new
    {
        Lemma = "sehen", PartOfSpeechCode = "verb", EntryKind = LexicalEntryKind.Word,
        IdentityProfile = Simple.ProfileVersion, VariantCode = Simple.VariantCode
    }, Json);

    private static string? Read(HistoryFixture fixture, bool chargeable)
    {
        var method = typeof(EfDictionaryAiRuntimeStore).GetMethod("HistoricalQueryChain", BindingFlags.NonPublic | BindingFlags.Static)!;
        try { return (string?)method.Invoke(null, [fixture.Job, fixture.Root,
            fixture.Job.CandidateId.HasValue ? fixture.Candidate : null, chargeable]); }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }

    private static void SetContext(DictionaryQueryJob job, string context) =>
        typeof(DictionaryQueryJob).GetProperty(nameof(DictionaryQueryJob.ContextJson))!.SetValue(job, context);

    private static HistoryFixture Fixture(bool candidateBacked, bool optional = false, bool acquired = true)
    {
        var now = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);
        var learning = Guid.NewGuid();
        var reference = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var root = new DictionaryQueryOperation("sehen", learning, learning, reference, Guid.NewGuid(), "{}", now, now);
        var candidate = new DictionaryQueryCandidate(root.Id, Guid.NewGuid(), 1, "candidate_1", "sehen", "verb",
            LexicalEntryKind.Word, Simple.ProfileVersion, Simple.VariantCode, now);
        candidate.Bind(ownerId, now);
        candidate.MarkUsable(now);
        var stage = optional ? DictionaryAiStage.Pronunciation : DictionaryAiStage.SenseInventory;
        var schema = optional ? DictionaryAiIdentityContract.Schema("pronunciation") : DictionaryAiIdentityContract.CoverageSchema;
        var job = new DictionaryQueryJob(root.Id,
            optional ? DictionaryQueryJobPurpose.Optional : DictionaryQueryJobPurpose.Assessment,
            stage, schema, null, candidateBacked ? candidate.Id : null, ownerId, now);
        var owner = new { lexemeRef = "lexeme_1", lemma = "sehen", partOfSpeechCode = "verb", entryKind = "word",
            lexicalIdentity = Simple, senses = Array.Empty<object>() };
        object existingData = optional ? new { lexeme = owner, forms = Array.Empty<object>(), pronunciations = Array.Empty<object>() } : owner;
        var request = new { schemaVersion = schema, stage = optional ? "pronunciation" : "sense_inventory",
            queryText = "sehen", queryLanguage = "de", learningLanguage = "de", referenceLanguage = "en",
            completenessProfileVersion = root.ProfileVersion, existingData };
        var context = JsonSerializer.Serialize(new
        {
            schemaVersion = "lexiloop-query-job-context-v3",
            binding = new { candidateId = candidate.Id, wordLexemeId = ownerId, learningLanguageId = learning,
                referenceLanguageId = reference, expectedLexicalIdentity = Simple,
                referenceMap = new[] { new { reference = "lexeme_1", entityKind = "lexeme", entityId = ownerId } } },
            request
        }, Json);
        if (acquired) job.Acquire(Guid.NewGuid(), context, now, root.ExpiresAtUtc,
            optional ? now.AddSeconds(300) : null);
        return new(root, job, candidate, now);
    }

    private sealed record HistoryFixture(DictionaryQueryOperation Root, DictionaryQueryJob Job,
        DictionaryQueryCandidate Candidate, DateTime Now);
}
