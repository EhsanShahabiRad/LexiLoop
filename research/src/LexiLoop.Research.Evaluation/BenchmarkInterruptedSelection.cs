using System.Text.Json;
using System.Text.Json.Nodes;

namespace LexiLoop.Research.Evaluation;

// Only a separately approved batch of certainly unstarted slots; never invents missing observations.
public sealed record BenchmarkInterruptedSelection(string Version, BenchmarkApproval SourceApproval,
    int InitializedPrefix, int RetainedNewDatabases, bool NoGenerationDispatched,
    string DirectInstructions, string DirectSchema)
{
    public const string CurrentVersion = "lexiloop-interrupted-selection-v1";
    public IReadOnlySet<int> UnstartedOrders()
    {
        BenchmarkValidation.Plan(SourceApproval.Plan); SourceApproval.Target.Validate();
        var total = SourceApproval.Plan.Repetitions * SourceApproval.Plan.Cases.Count * SourceApproval.Plan.Arms.Count;
        if (Version != CurrentVersion || SourceApproval.Id == Guid.Empty || !NoGenerationDispatched
            || !SourceApproval.Plan.Scenarios.SequenceEqual(new[] { "cold" }) || InitializedPrefix < 1
            || InitializedPrefix >= total || RetainedNewDatabases != InitializedPrefix)
            throw new BenchmarkException("ambiguous_interrupted_selection");
        return Enumerable.Range(InitializedPrefix+1,total-InitializedPrefix).ToHashSet();
    }
    public void ValidateApproval(BenchmarkApproval approval)
    {
        _ = UnstartedOrders();
        static bool Same<T>(T a,T b) => JsonNode.DeepEquals(JsonSerializer.SerializeToNode(a,BenchmarkProtocol.Json),
            JsonSerializer.SerializeToNode(b,BenchmarkProtocol.Json));
        if (approval.Id == SourceApproval.Id || approval.MaximumUsd > SourceApproval.MaximumUsd
            || !Same(SourceApproval.Plan,approval.Plan) || !Same(SourceApproval.Mapping,approval.Mapping)
            || !Same(SourceApproval.Content,approval.Content) || !Same(SourceApproval.Direct,approval.Direct)
            || !Same(SourceApproval.Target,approval.Target) || approval.Optimization is not null
            || SourceApproval.Optimization is not null || DirectInstructions != BenchmarkDirectClient.Instructions
            || !JsonNode.DeepEquals(JsonNode.Parse(DirectSchema),BenchmarkDirectClient.Schema()))
            throw new BenchmarkException("continuation_configuration_drift");
    }
}
