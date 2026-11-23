namespace LexiLoop.Application.Dictionary.Ai;

public sealed record DictionaryAiSenseInventoryRequest(
    string QueryText,
    string QueryLanguage,
    string LearningLanguage,
    string ReferenceLanguage,
    string CompletenessProfileVersion,
    DictionaryAiEnrichmentContext ExistingData)
{
    public string SchemaVersion => DictionaryAiEnrichmentContract.SenseInventorySchemaVersion;

    public string Stage => "sense_inventory";
}

public sealed record DictionaryAiSenseInventoryResult(
    string SchemaVersion,
    string Stage,
    string Status,
    DictionaryAiSenseInventoryData? Data,
    IReadOnlyList<DictionaryAiCorrectionProposal> CorrectionProposals,
    string? ReasonCode);

public sealed record DictionaryAiSenseInventoryData(
    IReadOnlyList<string> AcceptedSenseRefs,
    IReadOnlyList<DictionaryAiNewSense> NewSenses);

public sealed record DictionaryAiNewSense(
    string DefinitionText,
    string DefinitionLanguage,
    string? UsageNote,
    string? RegisterLabel,
    string? DomainLabel);

public interface IDictionaryAiSenseInventoryProvider
{
    Task<DictionaryAiSenseInventoryResult> ReviewAsync(
        DictionaryAiSenseInventoryRequest request,
        CancellationToken cancellationToken = default);
}
