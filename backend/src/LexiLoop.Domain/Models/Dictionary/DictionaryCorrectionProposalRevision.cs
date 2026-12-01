using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class DictionaryCorrectionProposalRevision : BaseEntity
{
    private DictionaryCorrectionProposalRevision()
    {
        ProposalPayload = ProviderId = ConfiguredModel = PromptVersion = ProviderSchemaVersion
            = ProfileVersion = LimitsVersion = string.Empty;
    }

    internal DictionaryCorrectionProposalRevision(DictionaryCorrectionProposal proposal, int revisionNumber,
        Guid captureId, Guid workItemId, string payload, string providerId, string configuredModel,
        string? returnedModel, string promptVersion, string providerSchemaVersion,
        string profileVersion, string limitsVersion, DateTime nowUtc)
    {
        Proposal = proposal;
        ProposalId = DomainGuard.RequireId(proposal.Id, nameof(proposal));
        if (revisionNumber is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(revisionNumber));
        RevisionNumber = revisionNumber;
        CaptureId = DomainGuard.RequireId(captureId, nameof(captureId));
        OriginWorkItemId = DomainGuard.RequireId(workItemId, nameof(workItemId));
        ProposalPayload = DictionaryCorrectionValue.JsonObject(payload, 65536);
        ProviderId = DictionaryCorrectionValue.Identifier(providerId, provider: true);
        ConfiguredModel = DictionaryCorrectionValue.Identifier(configuredModel, model: true);
        ReturnedModel = returnedModel is null ? null : DictionaryCorrectionValue.Identifier(returnedModel, model: true);
        PromptVersion = DictionaryCorrectionValue.Identifier(promptVersion);
        ProviderSchemaVersion = DictionaryCorrectionValue.Identifier(providerSchemaVersion);
        ProfileVersion = DictionaryCorrectionValue.Identifier(profileVersion);
        LimitsVersion = DictionaryCorrectionValue.Identifier(limitsVersion);
        CreatedAtUtc = DomainGuard.RequireUtc(nowUtc, nameof(nowUtc));
    }

    public Guid ProposalId { get; private set; }
    public int RevisionNumber { get; private set; }
    public Guid CaptureId { get; private set; }
    public Guid? OriginWorkItemId { get; private set; }
    public string ProposalPayload { get; private set; }
    public string ProviderId { get; private set; }
    public string ConfiguredModel { get; private set; }
    public string? ReturnedModel { get; private set; }
    public string PromptVersion { get; private set; }
    public string ProviderSchemaVersion { get; private set; }
    public string ProfileVersion { get; private set; }
    public string LimitsVersion { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DictionaryCorrectionProposal Proposal { get; private set; } = null!;
}
