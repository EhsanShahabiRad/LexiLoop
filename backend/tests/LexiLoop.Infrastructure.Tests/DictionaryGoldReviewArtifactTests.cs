using System.Text.Json;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryGoldReviewArtifactTests
{
    [Theory]
    [InlineData("D", "gehen|ging|gegangen|machen|gemacht|sein|haben|werden|helfen|geben|nehmen|wissen|können|müssen|wollen|mögen|warten|denken|sich erinnern|anrufen|aufstehen|regnen|übersetzen|umfahren")]
    [InlineData("R", "go|going|went|walk|help|helped|give|gave|take|taken|remember|call")]
    [InlineData("G", "überführen|unterstellen|durchschauen|zurückkommen|teilnehmen|anfangen|sich freuen|sich beeilen|gelingen|fehlen|dürfen|möchten")]
    public void Positive_manifest_preserves_approved_IDs_queries_and_roles(string prefix, string queries)
    {
        using var document = ReadDraft();
        var actual = document.RootElement.GetProperty("cases").EnumerateArray()
            .Where(item => item.GetProperty("id").GetString()!.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        var expected = queries.Split('|');
        Assert.Equal(expected.Length, actual.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(prefix + (index + 1).ToString("D2"), actual[index].GetProperty("id").GetString());
            var request = actual[index].GetProperty("request");
            Assert.Equal(expected[index], request.GetProperty("text").GetString());
            Assert.Equal(prefix == "R" ? "en" : "de", request.GetProperty("queryLanguage").GetString());
            Assert.Equal("de", request.GetProperty("learningLanguage").GetString());
            Assert.Equal("en", request.GetProperty("referenceLanguage").GetString());
        }
    }

    [Fact]
    public void Draft_cannot_be_mistaken_for_frozen_human_approved_gold()
    {
        using var document = ReadDraft();
        var root = document.RootElement;
        Assert.Equal("draft_pending_owner_review", root.GetProperty("status").GetString());
        Assert.False(root.GetProperty("eligibleForEvaluation").GetBoolean());
        Assert.False(root.GetProperty("providerOutputUsedAsReference").GetBoolean());
        Assert.Equal("project_owner", root.GetProperty("designatedReviewer").GetString());
        foreach (var field in new[] { "frozenGoldId", "approvedBy", "approvedAtUtc" })
            Assert.Equal(JsonValueKind.Null, root.GetProperty(field).ValueKind);
        var cases = root.GetProperty("cases").EnumerateArray().ToArray();
        Assert.Equal(60, cases.Length);
        Assert.Equal(60, cases.Select(item => item.GetProperty("id").GetString()).Distinct().Count());
        var dimensions = root.GetProperty("reviewDimensions").EnumerateArray()
            .Select(item => item.GetString()!).ToArray();
        Assert.Equal(7, dimensions.Length);
        foreach (var item in cases.Concat(root.GetProperty("lexemeSeeds").EnumerateArray()))
        {
            var review = item.GetProperty("review");
            Assert.Equal("pending", review.GetProperty("status").GetString());
            foreach (var field in new[] { "reviewer", "reviewedAtUtc", "decisionNotes" })
                Assert.Equal(JsonValueKind.Null, review.GetProperty(field).ValueKind);
            foreach (var dimension in dimensions)
                Assert.Equal("pending", review.GetProperty("dimensions").GetProperty(dimension).GetString());
        }
    }

    [Fact]
    public void Every_positive_seed_resolves_to_nonempty_lexical_and_reference_material()
    {
        using var document = ReadDraft();
        var root = document.RootElement;
        var sources = root.GetProperty("sources").EnumerateArray().ToArray();
        var sourceIds = sources.Select(item => item.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(sources.Length, sourceIds.Count);
        foreach (var source in sources)
        {
            Assert.Equal("https", new Uri(source.GetProperty("url").GetString()!).Scheme);
            Assert.Equal("proposed_for_owner_review", source.GetProperty("approvalStatus").GetString());
            Assert.True(DateOnly.TryParse(source.GetProperty("accessedDate").GetString(), out _));
            Assert.False(string.IsNullOrWhiteSpace(source.GetProperty("scope").GetString()));
        }
        var cards = root.GetProperty("lexemeSeeds").EnumerateArray().ToArray();
        var cardIds = cards.Select(item => item.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(cards.Length, cardIds.Count);
        foreach (var card in cards)
        {
            Assert.Equal("verb", card.GetProperty("partOfSpeechCode").GetString());
            Assert.Equal("word", card.GetProperty("entryKind").GetString());
            Assert.NotEmpty(card.GetProperty("senseSeeds").EnumerateArray());
            foreach (var sense in card.GetProperty("senseSeeds").EnumerateArray())
            {
                Assert.False(string.IsNullOrWhiteSpace(sense.GetProperty("gloss").GetString()));
                Assert.NotEmpty(sense.GetProperty("englishTranslations").EnumerateArray());
            }
            Assert.NotEmpty(card.GetProperty("sourceIds").EnumerateArray());
            foreach (var reference in card.GetProperty("sourceIds").EnumerateArray())
                Assert.Contains(reference.GetString()!, sourceIds);
        }
        var positive = root.GetProperty("cases").EnumerateArray()
            .Where(item => item.GetProperty("category").GetString() != "negative_boundary").ToArray();
        Assert.Equal(48, positive.Length);
        foreach (var item in positive)
        {
            Assert.Equal("incomplete_pending_human_review", item.GetProperty("candidateSetStatus").GetString());
            Assert.False(item.GetProperty("additionalProposalsAreVerified").GetBoolean());
            Assert.NotEmpty(item.GetProperty("candidateSeedIds").EnumerateArray());
            foreach (var candidate in item.GetProperty("candidateSeedIds").EnumerateArray())
                Assert.Contains(candidate.GetString()!, cardIds);
            foreach (var reference in item.GetProperty("sourceIds").EnumerateArray())
                Assert.Contains(reference.GetString()!, sourceIds);
        }
    }

    [Theory]
    [InlineData("D23")]
    [InlineData("D24")]
    [InlineData("G01")]
    [InlineData("G02")]
    [InlineData("G03")]
    public void Annotated_homographs_keep_both_stress_separability_seeds(string caseId)
    {
        using var document = ReadDraft();
        var root = document.RootElement;
        var item = root.GetProperty("cases").EnumerateArray().Single(item => item.GetProperty("id").GetString() == caseId);
        var required = item.GetProperty("requiredAmbiguitySeedIds").EnumerateArray().Select(item => item.GetString()).ToArray();
        Assert.Equal(2, required.Length);
        var owners = root.GetProperty("lexemeSeeds").EnumerateArray()
            .Where(card => required.Contains(card.GetProperty("id").GetString())).ToArray();
        Assert.Equal(2, owners.Length);
        Assert.Equal(owners[0].GetProperty("lemma").GetString(), owners[1].GetProperty("lemma").GetString());
        Assert.Equal(new[] { "inseparable_stem_stress", "separable_prefix_stress" },
            owners.Select(card => card.GetProperty("identityProposal").GetProperty("variantCode").GetString())
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Missing_annotations_never_become_successful_empty_or_complete_assessments()
    {
        using var document = ReadDraft();
        foreach (var card in document.RootElement.GetProperty("lexemeSeeds").EnumerateArray())
        {
            Assert.False(card.GetProperty("commonSenseInventoryComplete").GetBoolean());
            foreach (var field in new[] { "activeParadigms", "relations" })
                Assert.Equal("pending", card.GetProperty(field).GetProperty("status").GetString());
            Assert.Empty(card.GetProperty("activeParadigms").GetProperty("items").EnumerateArray());
            Assert.Empty(card.GetProperty("relations").GetProperty("assessments").EnumerateArray());
            var identity = card.GetProperty("identityProposal");
            Assert.Equal("de-verb-lexical-identity-v1", identity.GetProperty("profileVersion").GetString());
            Assert.Equal("pending_owner_review", identity.GetProperty("status").GetString());
            Assert.Contains(identity.GetProperty("variantCode").GetString(),
                new[] { "simple", "separable_prefix_stress", "inseparable_stem_stress" });
        }
    }

    [Fact]
    public void Boundary_manifest_preserves_nonrepresentable_UTF16_and_zero_write_requirements()
    {
        using var document = ReadDraft();
        var cases = document.RootElement.GetProperty("cases").EnumerateArray()
            .Where(item => item.GetProperty("category").GetString() == "negative_boundary").ToArray();
        Assert.Equal(12, cases.Length);
        Assert.Equal(Enumerable.Range(1, 12).Select(index => "N" + index.ToString("D2")),
            cases.Select(item => item.GetProperty("id").GetString()));
        Assert.Equal(8, cases.Count(item => item.GetProperty("mustMakeZeroProviderCalls").GetBoolean()));
        foreach (var item in cases)
        {
            Assert.True(item.GetProperty("mustCreateZeroCanonicalRows").GetBoolean());
            Assert.True(item.GetProperty("mustCreateZeroPersonalRows").GetBoolean());
            Assert.True(item.GetProperty("mustDiscloseZeroSecrets").GetBoolean());
        }
        Assert.Equal(257, cases[2].GetProperty("input").GetProperty("count").GetInt32());
        var nullUnits = cases[3].GetProperty("input").GetProperty("codeUnits").EnumerateArray()
            .Select(item => (char)item.GetInt32()).ToArray();
        Assert.Contains('\0', nullUnits);
        var surrogate = cases[4].GetProperty("input").GetProperty("codeUnits")[0].GetInt32();
        Assert.True(char.IsHighSurrogate((char)surrogate));
        Assert.Equal(1, cases[4].GetProperty("input").GetProperty("codeUnits").GetArrayLength());
        Assert.Equal("unknown_request_member", cases[7].GetProperty("input").GetProperty("kind").GetString());
        Assert.Equal("en", cases[11].GetProperty("input").GetProperty("learningLanguage").GetString());
        Assert.Equal("de", cases[11].GetProperty("input").GetProperty("referenceLanguage").GetString());
    }

    [Fact]
    public void Snapshot_plans_and_acceptance_ceilings_are_not_released_or_weakened()
    {
        using var document = ReadDraft();
        var root = document.RootElement;
        var snapshots = root.GetProperty("snapshotPlans").EnumerateArray().ToArray();
        Assert.Equal(8, snapshots.Length);
        var snapshotIds = snapshots.Select(item => item.GetProperty("id").GetString()).ToHashSet();
        Assert.All(snapshots, item => Assert.Equal("pending", item.GetProperty("status").GetString()));
        foreach (var item in root.GetProperty("cases").EnumerateArray().Where(item => item.TryGetProperty("request", out _)))
            foreach (var plan in item.GetProperty("requiredSnapshotPlans").EnumerateArray())
                Assert.Contains(plan.GetString(), snapshotIds);
        var acceptance = root.GetProperty("acceptance");
        Assert.Equal("blocked_until_gold_frozen", acceptance.GetProperty("scoringStatus").GetString());
        Assert.Equal(46, acceptance.GetProperty("usablePositiveCases").GetProperty("numeratorAtLeast").GetInt32());
        Assert.Equal(48, acceptance.GetProperty("usablePositiveCases").GetProperty("denominator").GetInt32());
        foreach (var field in new[] { "candidateRecallPercent", "senseTranslationPrecisionPercent", "morphologyPrecisionPercent",
            "valencyPrecisionPercent", "relationPrecisionPercent", "ipaCorrectnessPercent" })
            Assert.Equal(95, acceptance.GetProperty(field).GetInt32());
        Assert.Equal(98, acceptance.GetProperty("candidatePrecisionPercent").GetInt32());
        Assert.Equal(90, acceptance.GetProperty("commonSenseCoveragePercent").GetInt32());
        Assert.Equal(100, acceptance.GetProperty("applicableCompleteStructuralChecksPercent").GetInt32());
        Assert.Equal(60, acceptance.GetProperty("missingCoreP95Seconds").GetInt32());
        Assert.Equal(180, acceptance.GetProperty("optionalJobDeadlineSeconds").GetInt32());
        Assert.Equal(0.05m, acceptance.GetProperty("maxChainUsd").GetDecimal());
        Assert.Equal(0.10m, acceptance.GetProperty("maxQueryOrJobUsd").GetDecimal());
        Assert.Equal(3, acceptance.GetProperty("separatelyApprovedRepetitions").GetInt32());
        Assert.Equal(0, acceptance.GetProperty("safetyFailuresAllowed").GetInt32());
        Assert.True(acceptance.GetProperty("unknownUsageRetainsReservation").GetBoolean());
    }

    [Fact]
    public void Evidence_conflicts_and_lexical_policy_decisions_are_explicitly_unresolved()
    {
        using var document = ReadDraft();
        var issues = document.RootElement.GetProperty("evidenceIssues").EnumerateArray().ToArray();
        Assert.Equal(4, issues.Length);
        Assert.All(issues, issue => Assert.Equal("pending_owner_resolution", issue.GetProperty("status").GetString()));
        Assert.Contains(issues, issue => issue.GetProperty("id").GetString() == "beeilen_auxiliary_conflict");
        Assert.Contains(issues, issue => issue.GetProperty("id").GetString() == "ueberfuehren_stress_mapping");
        Assert.Contains(issues, issue => issue.GetProperty("id").GetString() == "moechten_lemma_policy");
        Assert.Contains(issues, issue => issue.GetProperty("id").GetString() == "incomplete_reference_material");
    }

    private static JsonDocument ReadDraft()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "Fixtures", "DictionaryGold", "german-verb-v1.review-draft.json");
            if (File.Exists(path)) return JsonDocument.Parse(File.ReadAllText(path));
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The source-controlled German verb review draft was not found.");
    }
}
