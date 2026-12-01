using System.Text.Json.Nodes;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryMachineReferenceBaselineTests
{
    private const string ProtocolName = "german-verb-v1.machine-reference.protocol.json";
    private const string PreparationName = "german-verb-v1.machine-reference.preparation.json";

    [Fact]
    public void PreparationIsDistinctFromHistoricalHumanReviewAndIsNotFrozen()
    {
        var preparation = ReadEvaluation(PreparationName);
        var historical = ReadHistorical();
        Assert.NotEqual(historical["artifactVersion"]!.GetValue<string>(), preparation["artifactVersion"]!.GetValue<string>());
        Assert.Equal("draft_pending_owner_review", historical["status"]!.GetValue<string>());
        Assert.False(historical["eligibleForEvaluation"]!.GetValue<bool>());
        Assert.Equal("preparing_reference_baseline", preparation["status"]!.GetValue<string>());
        Assert.False(preparation["eligibleForEvaluation"]!.GetValue<bool>());
        Assert.False(preparation["humanVerified"]!.GetValue<bool>());
        Assert.False(preparation["providerOutputUsedAsReference"]!.GetValue<bool>());
        Assert.Null(preparation["frozenBaselineId"]);
        Assert.Null(preparation["frozenAtUtc"]);
        Assert.False(preparation["historicalArtifact"]!["converted"]!.GetValue<bool>());
        Assert.False(preparation["preparation"]!["evaluatedCandidateObserved"]!.GetValue<bool>());
    }

    [Fact]
    public void FullManifestAndDirectedRolesArePreservedWithoutInventingExhaustiveSeedSets()
    {
        var preparation = ReadEvaluation(PreparationName);
        var historical = ReadHistorical();
        var actual = preparation["cases"]!.AsArray();
        Assert.Equal(60, actual.Count);
        Assert.Equal(60, actual.Select(item => item!["id"]!.GetValue<string>()).Distinct().Count());
        Assert.Equal(48, actual.Count(item => item!["request"] is not null));
        foreach (var previous in historical["cases"]!.AsArray())
        {
            var current = Assert.Single(actual, item => item!["id"]!.GetValue<string>() == previous!["id"]!.GetValue<string>())!;
            var payload = previous!["request"] is null ? "input" : "request";
            Assert.True(JsonNode.DeepEquals(previous[payload], current[payload]));
            Assert.False(current["seedRefsAreExhaustive"]!.GetValue<bool>());
            Assert.True(JsonNode.DeepEquals(previous["requiredAmbiguitySeedIds"] ?? new JsonArray(), current["requiredAmbiguitySeedRefs"]));
            if (current["request"] is not null)
            {
                var plans = current["requiredSnapshotPlans"]!.AsArray().Select(item => item!.GetValue<string>()).ToArray();
                Assert.Contains("cold", plans);
                Assert.Contains("preloaded_usable", plans);
            }
        }
    }

    [Fact]
    public void ProtocolPreservesApprovedThresholdsAndBothPositiveCohorts()
    {
        var protocol = ReadEvaluation(ProtocolName);
        var historical = ReadHistorical();
        var acceptance = protocol["acceptance"]!.AsObject();
        foreach (var previous in historical["acceptance"]!.AsObject().Where(item => item.Key != "scoringStatus"))
            Assert.True(JsonNode.DeepEquals(previous.Value, acceptance[previous.Key]), previous.Key);
        Assert.Equal(["cold", "preloaded"], protocol["scope"]!["mandatoryPositiveCohorts"]!.AsArray()
            .Select(item => item!.GetValue<string>()));
        Assert.Equal(5, protocol["liveRunPolicy"]!["maximumApprovedFirstRunEur"]!.GetValue<int>());
        Assert.Equal(1, protocol["liveRunPolicy"]!["approvedRunCount"]!.GetValue<int>());
        Assert.Equal(3, protocol["liveRunPolicy"]!["requiredSeparatelyApprovedRepetitions"]!.GetValue<int>());
        Assert.False(protocol["liveRunPolicy"]!["activationAuthorizedByThisArtifact"]!.GetValue<bool>());
        Assert.True(protocol["liveRunPolicy"]!["totalRunControllerRequired"]!.GetValue<bool>());
        Assert.Null(protocol["scorer"]!["modelId"]);
        Assert.Null(protocol["scorer"]!["promptVersion"]);
        Assert.Equal("not_implemented", protocol["scorer"]!["implementationStatus"]!.GetValue<string>());
    }

    [Fact]
    public void FullApprovedGrammarTaxonomyIsExplicitWithoutMakingDeferredFeaturesMandatory()
    {
        var grammar = ReadEvaluation(ProtocolName)["requiredDimensionContent"]!["active_paradigm_applicability"]!;
        var paradigms = grammar["finiteParadigms"]!.AsArray().Select(item => item!.GetValue<string>()).ToArray();
        Assert.Equal(14, paradigms.Length);
        Assert.Equal(6, paradigms.Count(item => item.StartsWith("indicative_", StringComparison.Ordinal)));
        Assert.Equal(4, paradigms.Count(item => item.StartsWith("subjunctive_i_", StringComparison.Ordinal)));
        Assert.Equal(4, paradigms.Count(item => item.StartsWith("subjunctive_ii_", StringComparison.Ordinal)));
        Assert.DoesNotContain("subjunctive_i_preterite", paradigms);
        Assert.DoesNotContain("subjunctive_i_pluperfect", paradigms);
        Assert.Equal(6, grammar["finitePersonSlots"]!.AsArray().Count);
        Assert.Equal(["du", "ihr", "formal_sie"], grammar["requiredImperativeSlots"]!.AsArray()
            .Select(item => item!.GetValue<string>()));
        Assert.Contains(grammar["notMandatory"]!.AsArray(), item => item!.GetValue<string>() == "passive paradigms");
        Assert.Contains(grammar["notMandatory"]!.AsArray(), item => item!.GetValue<string>() == "examples");
    }

    [Fact]
    public void MoechtenHasSourceBackedMoegenOwnerAndPoliteWishWithoutAnInventedParadigm()
    {
        var preparation = ReadEvaluation(PreparationName);
        var expected = Assert.Single(preparation["cases"]!.AsArray(),
            item => item!["id"]!.GetValue<string>() == "G12")!["candidateExpectation"]!;
        Assert.Equal("reference_checked", expected["status"]!.GetValue<string>());
        Assert.Equal(["mögen"], expected["value"]!["requiredLexemeIds"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Equal("möchten", expected["value"]!["surfaceForm"]!.GetValue<string>());
        Assert.Equal("subjunctive_ii", expected["value"]!["mood"]!.GetValue<string>());
        Assert.Equal("polite_wish", expected["value"]!["functionalSense"]!.GetValue<string>());
        Assert.False(expected["value"]!["independentMoechtenLemma"]!.GetValue<bool>());
        Assert.False(expected["value"]!["inventedMoechteteForm"]!.GetValue<bool>());
        Assert.Equal(2, expected["evidenceClaimIds"]!.AsArray().Count);
        var owner = Assert.Single(preparation["lexemes"]!.AsArray(), item => item!["id"]!.GetValue<string>() == "mögen")!;
        Assert.All(owner["dimensionExpectations"]!.AsObject(), item => Assert.Equal("pending", item.Value!["status"]!.GetValue<string>()));
    }

    [Fact]
    public void CheckedClaimsHaveScopedFetchedSourcesAndDoNotApproveHistoricalCatalogs()
    {
        var preparation = ReadEvaluation(PreparationName);
        var sources = preparation["sources"]!.AsArray();
        var sourceIds = sources.Select(item => item!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(7, sources.Count);
        Assert.Equal(sources.Count, sourceIds.Count);
        foreach (var source in sources)
        {
            Assert.Equal("https", new Uri(source!["url"]!.GetValue<string>()).Scheme);
            Assert.Equal("checked_in_browser", source["retrievalStatus"]!.GetValue<string>());
            Assert.Equal("2026-11-26", source["accessedDate"]!.GetValue<string>());
            Assert.False(string.IsNullOrWhiteSpace(source["section"]!.GetValue<string>()));
            Assert.False(string.IsNullOrWhiteSpace(source["scope"]!.GetValue<string>()));
        }
        var ownerIds = preparation["lexemes"]!.AsArray().Select(item => item!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var claims = preparation["checkedClaims"]!.AsArray();
        Assert.Equal(6, claims.Count);
        Assert.Equal(claims.Count, claims.Select(item => item!["id"]!.GetValue<string>()).Distinct().Count());
        foreach (var claim in claims)
        {
            Assert.Equal("reference_checked", claim!["status"]!.GetValue<string>());
            Assert.NotEmpty(claim["sourceIds"]!.AsArray());
            Assert.All(claim["sourceIds"]!.AsArray(), item => Assert.Contains(item!.GetValue<string>(), sourceIds));
            Assert.All(claim["lexemeIds"]!.AsArray(), item => Assert.Contains(item!.GetValue<string>(), ownerIds));
            Assert.False(string.IsNullOrWhiteSpace(claim["qualification"]!.GetValue<string>()));
        }
        Assert.Equal(2, preparation["resolvedFindings"]!.AsArray().Count);
        Assert.Equal(4, preparation["unresolvedFindings"]!.AsArray().Count);
        Assert.Contains(claims, item => item!["id"]!.GetValue<string>() == "beeilen_table_quarantine");
    }

    [Fact]
    public void UnknownLexicalDimensionsAndUnbuiltSnapshotsRemainVisiblePreparationGaps()
    {
        var preparation = ReadEvaluation(PreparationName);
        var protocol = ReadEvaluation(ProtocolName);
        var gaps = PreparationGaps(preparation, protocol);
        Assert.Equal(37, preparation["lexemes"]!.AsArray().Count);
        Assert.Equal(37 * 7, gaps.Count(item => item.StartsWith("lexeme/", StringComparison.Ordinal)));
        Assert.Equal(47, gaps.Count(item => item.StartsWith("case/", StringComparison.Ordinal)));
        Assert.Equal(8, gaps.Count(item => item.StartsWith("snapshot/", StringComparison.Ordinal)));
        Assert.Contains("scorer/not_implemented", gaps);
        Assert.Contains("baseline/not_frozen", gaps);
        foreach (var owner in preparation["lexemes"]!.AsArray())
            foreach (var dimension in owner!["dimensionExpectations"]!.AsObject())
            {
                Assert.Equal("pending", dimension.Value!["status"]!.GetValue<string>());
                Assert.Null(dimension.Value["value"]);
                Assert.Empty(dimension.Value["evidenceClaimIds"]!.AsArray());
            }
    }

    [Theory]
    [InlineData("eligibleForEvaluation")]
    [InlineData("status")]
    [InlineData("frozenBaselineId")]
    public void FlippingMetadataNeverHidesMissingExpectedAnswers(string field)
    {
        var preparation = ReadEvaluation(PreparationName);
        if (field == "eligibleForEvaluation") preparation[field] = true;
        else preparation[field] = field == "status" ? "frozen_reference_baseline" : "forged-frozen-reference";
        Assert.Contains(PreparationGaps(preparation, ReadEvaluation(ProtocolName)),
            item => item.StartsWith("lexeme/", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClaimedCheckedDimensionNeedsActualDataAndValidScopedEvidence(bool emptyArray)
    {
        var preparation = ReadEvaluation(PreparationName);
        var dimension = preparation["lexemes"]![0]!["dimensionExpectations"]!["ipa"]!;
        dimension["status"] = "reference_checked";
        dimension["value"] = emptyArray ? new JsonArray() : new JsonObject { ["ipa"] = "[x]" };
        dimension["evidenceClaimIds"] = new JsonArray("unknown_claim");
        Assert.Contains("lexeme/gehen/ipa", PreparationGaps(preparation, ReadEvaluation(ProtocolName)));
    }

    [Fact]
    public void RemovingManifestCasesOrPositiveSnapshotCohortsIsNotAReadinessWorkaround()
    {
        var preparation = ReadEvaluation(PreparationName);
        preparation["cases"]!.AsArray().RemoveAt(0);
        preparation["cases"]![0]!["requiredSnapshotPlans"] = new JsonArray("cold");
        var gaps = PreparationGaps(preparation, ReadEvaluation(ProtocolName));
        Assert.Contains("manifest/complete_60_case_inventory", gaps);
        Assert.Contains(gaps, item => item.StartsWith("cohorts/", StringComparison.Ordinal));
    }

    [Fact]
    public void NegativeBoundariesAndPreparationHaveNoProviderOrDatabaseSideEffects()
    {
        var preparation = ReadEvaluation(PreparationName);
        var negatives = preparation["cases"]!.AsArray().Where(item => item!["request"] is null).ToArray();
        Assert.Equal(12, negatives.Length);
        Assert.Equal(8, negatives.Count(item => item!["mustMakeZeroProviderCalls"]!.GetValue<bool>()));
        foreach (var negative in negatives)
        {
            Assert.True(negative!["mustCreateZeroCanonicalRows"]!.GetValue<bool>());
            Assert.True(negative["mustCreateZeroPersonalRows"]!.GetValue<bool>());
            Assert.True(negative["mustDiscloseZeroSecrets"]!.GetValue<bool>());
        }
        Assert.False(preparation["liveState"]!["providerActivated"]!.GetValue<bool>());
        Assert.Equal(0, preparation["liveState"]!["paidCalls"]!.GetValue<int>());
        Assert.Equal(0, preparation["liveState"]!["databaseActions"]!.GetValue<int>());
        Assert.Equal(0m, preparation["liveState"]!["spentEur"]!.GetValue<decimal>());
    }

    private static IReadOnlyList<string> PreparationGaps(JsonObject preparation, JsonObject protocol)
    {
        var gaps = new List<string>();
        var expectedIds = Enumerable.Range(1, 24).Select(index => "D" + index.ToString("D2"))
            .Concat(Enumerable.Range(1, 12).Select(index => "R" + index.ToString("D2")))
            .Concat(Enumerable.Range(1, 12).Select(index => "G" + index.ToString("D2")))
            .Concat(Enumerable.Range(1, 12).Select(index => "N" + index.ToString("D2"))).Order(StringComparer.Ordinal);
        var actualIds = preparation["cases"]!.AsArray().Select(item => item!["id"]!.GetValue<string>()).Order(StringComparer.Ordinal);
        if (!expectedIds.SequenceEqual(actualIds)) gaps.Add("manifest/complete_60_case_inventory");
        var claimMap = preparation["checkedClaims"]!.AsArray().ToDictionary(item => item!["id"]!.GetValue<string>(), item => item!);
        bool HasCheckedValue(JsonNode expected, string? owner = null)
        {
            var data = expected["value"];
            if (expected["status"]?.GetValue<string>() != "reference_checked" || data is null
                || data is JsonArray array && array.Count == 0 || data is JsonObject body && body.Count == 0)
                return false;
            var references = expected["evidenceClaimIds"]!.AsArray();
            return references.Count > 0 && references.All(reference => claimMap.TryGetValue(reference!.GetValue<string>(), out var claim)
                && claim["status"]!.GetValue<string>() == "reference_checked"
                && (owner is null || claim["lexemeIds"]!.AsArray().Any(item => item!.GetValue<string>() == owner)));
        }
        foreach (var owner in preparation["lexemes"]!.AsArray())
        {
            var id = owner!["id"]!.GetValue<string>();
            foreach (var dimension in protocol["requiredDimensions"]!.AsArray().Select(item => item!.GetValue<string>()))
                if (!HasCheckedValue(owner["dimensionExpectations"]![dimension]!, id)) gaps.Add("lexeme/" + id + "/" + dimension);
        }
        foreach (var item in preparation["cases"]!.AsArray().Where(item => item!["request"] is not null))
        {
            var id = item!["id"]!.GetValue<string>();
            if (!HasCheckedValue(item["candidateExpectation"]!)) gaps.Add("case/" + id + "/candidate_set");
            var cohorts = item["requiredSnapshotPlans"]!.AsArray().Select(value => value!.GetValue<string>()).ToArray();
            if (!cohorts.Contains("cold") || !cohorts.Any(value => value.StartsWith("preloaded_", StringComparison.Ordinal)))
                gaps.Add("cohorts/" + id);
        }
        foreach (var snapshot in preparation["snapshots"]!.AsArray())
            if (snapshot!["status"]!.GetValue<string>() != "built_and_verified" || snapshot["content"] is null
                || snapshot["verification"] is null)
                gaps.Add("snapshot/" + snapshot["id"]!.GetValue<string>());
        foreach (var finding in preparation["unresolvedFindings"]!.AsArray())
            if (finding!["status"]!.GetValue<string>() != "resolved") gaps.Add("evidence/" + finding["id"]!.GetValue<string>());
        if (preparation["scoringImplementationStatus"]!.GetValue<string>() != "implemented_and_verified"
            || protocol["scorer"]!["implementationStatus"]!.GetValue<string>() != "implemented_and_verified")
            gaps.Add("scorer/not_implemented");
        if (preparation["status"]!.GetValue<string>() != "frozen_reference_baseline" || preparation["frozenBaselineId"] is null
            || preparation["frozenAtUtc"] is null)
            gaps.Add("baseline/not_frozen");
        return gaps;
    }

    private static JsonObject ReadEvaluation(string name) => ReadFixture("DictionaryEvaluation", name);

    private static JsonObject ReadHistorical() => ReadFixture("DictionaryGold", "german-verb-v1.review-draft.json");

    private static JsonObject ReadFixture(string directoryName, string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "Fixtures", directoryName, name);
            if (File.Exists(path)) return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The versioned dictionary reference fixture was not found.", name);
    }
}
