using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public class DictionaryAiWorkItem : AggregateRoot
{
    private DictionaryAiWorkItem()
    {
        OperationKey = string.Empty;
        SchemaVersion = string.Empty;
    }

    private DictionaryAiWorkItem(
        string operationKey,
        DictionaryAiStage stage,
        Guid learningLanguageId,
        Guid referenceLanguageId,
        string schemaVersion,
        DictionaryComponentState? componentState,
        Guid? queryLanguageId,
        string? normalizedQueryText,
        int? requestedContentRevision,
        string? completenessProfileVersion,
        Guid? providerSourceId)
    {
        ValidateLanguagePair(learningLanguageId, referenceLanguageId);

        OperationKey = DictionaryText.Identity(operationKey, nameof(operationKey));
        Stage = stage;
        Status = DictionaryAiWorkStatus.Pending;
        ComponentState = componentState;
        ComponentStateId = componentState?.Id;
        LearningLanguageId = DomainGuard.RequireId(learningLanguageId, nameof(learningLanguageId));
        ReferenceLanguageId = DomainGuard.RequireId(referenceLanguageId, nameof(referenceLanguageId));
        QueryLanguageId = RequireOptionalId(queryLanguageId, nameof(queryLanguageId));
        NormalizedQueryText = DictionaryText.OptionalIdentity(normalizedQueryText);
        RequestedContentRevision = requestedContentRevision;
        SchemaVersion = DictionaryText.Identity(schemaVersion, nameof(schemaVersion));
        CompletenessProfileVersion = DictionaryText.Optional(completenessProfileVersion);
        ProviderSourceId = RequireOptionalId(providerSourceId, nameof(providerSourceId));
        CreatedAtUtc = DomainGuard.UtcNow();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public string OperationKey { get; private set; }

    public DictionaryAiStage Stage { get; private set; }

    public DictionaryAiWorkStatus Status { get; private set; }

    public Guid? ComponentStateId { get; private set; }

    public Guid LearningLanguageId { get; private set; }

    public Guid ReferenceLanguageId { get; private set; }

    public Guid? QueryLanguageId { get; private set; }

    public string? NormalizedQueryText { get; private set; }

    public int? RequestedContentRevision { get; private set; }

    public string SchemaVersion { get; private set; }

    public string? CompletenessProfileVersion { get; private set; }

    public Guid? ProviderSourceId { get; private set; }

    public Guid? LeaseToken { get; private set; }

    public DateTime? LeaseExpiresAtUtc { get; private set; }

    public int AttemptCount { get; private set; }

    public string? LastFailureCode { get; private set; }

    public DateTime? StartedAtUtc { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    public DateTime? RetentionExpiresAtUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public DictionaryComponentState? ComponentState { get; private set; }

    public static DictionaryAiWorkItem CreateQueryResolution(
        string operationKey,
        Guid learningLanguageId,
        Guid referenceLanguageId,
        Guid queryLanguageId,
        string normalizedQueryText,
        string schemaVersion,
        Guid? providerSourceId = null)
    {
        if (queryLanguageId != learningLanguageId && queryLanguageId != referenceLanguageId)
        {
            throw new ArgumentException(
                "Query language must match the learning or reference language.",
                nameof(queryLanguageId));
        }

        return new DictionaryAiWorkItem(
            operationKey,
            DictionaryAiStage.QueryResolution,
            learningLanguageId,
            referenceLanguageId,
            schemaVersion,
            componentState: null,
            queryLanguageId: queryLanguageId,
            normalizedQueryText: DictionaryText.Search(normalizedQueryText, nameof(normalizedQueryText)),
            requestedContentRevision: null,
            completenessProfileVersion: null,
            providerSourceId: providerSourceId);
    }

    public static DictionaryAiWorkItem CreateComponentWork(
        string operationKey,
        DictionaryAiStage stage,
        DictionaryComponentState componentState,
        Guid learningLanguageId,
        Guid referenceLanguageId,
        int requestedContentRevision,
        string schemaVersion,
        string? completenessProfileVersion = null,
        Guid? providerSourceId = null)
    {
        ArgumentNullException.ThrowIfNull(componentState);

        if (stage == DictionaryAiStage.QueryResolution)
        {
            throw new ArgumentException("Query resolution work cannot reference component state.", nameof(stage));
        }

        if (requestedContentRevision <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(requestedContentRevision),
                "Requested content revision must be positive.");
        }

        if (requestedContentRevision != componentState.ContentRevision)
        {
            throw new ArgumentException(
                "Requested content revision must match the current component content revision.",
                nameof(requestedContentRevision));
        }

        if (componentState.WordLexeme.Word.LanguageId != learningLanguageId)
        {
            throw new ArgumentException(
                "Component state must belong to the learning language.",
                nameof(learningLanguageId));
        }

        if (componentState.ReferenceLanguageId.HasValue
            && componentState.ReferenceLanguageId.Value != referenceLanguageId)
        {
            throw new ArgumentException(
                "Component state reference language must match the work item reference language.",
                nameof(referenceLanguageId));
        }

        ValidateComponentStage(stage, componentState.ComponentType);

        return new DictionaryAiWorkItem(
            operationKey,
            stage,
            learningLanguageId,
            referenceLanguageId,
            schemaVersion,
            componentState: componentState,
            queryLanguageId: null,
            normalizedQueryText: null,
            requestedContentRevision: requestedContentRevision,
            completenessProfileVersion: completenessProfileVersion,
            providerSourceId: providerSourceId);
    }

    private static void ValidateLanguagePair(Guid learningLanguageId, Guid referenceLanguageId)
    {
        DomainGuard.RequireId(learningLanguageId, nameof(learningLanguageId));
        DomainGuard.RequireId(referenceLanguageId, nameof(referenceLanguageId));

        if (learningLanguageId == referenceLanguageId)
        {
            throw new ArgumentException("Learning and reference languages must differ.");
        }
    }

    private static void ValidateComponentStage(
        DictionaryAiStage stage,
        DictionaryComponentType componentType)
    {
        var expectedStage = componentType switch
        {
            DictionaryComponentType.SenseInventory => DictionaryAiStage.SenseInventory,
            DictionaryComponentType.Translations => DictionaryAiStage.TranslationCompletion,
            DictionaryComponentType.GrammarMorphology => DictionaryAiStage.GrammarMorphology,
            DictionaryComponentType.LexicalRelations or DictionaryComponentType.SenseDetails => DictionaryAiStage.LexicalRelations,
            DictionaryComponentType.Pronunciations => DictionaryAiStage.Pronunciation,
            DictionaryComponentType.Examples => DictionaryAiStage.Examples,
            _ => throw new ArgumentOutOfRangeException(nameof(componentType))
        };

        if (stage != expectedStage)
        {
            throw new ArgumentException(
                "AI work stage does not match the referenced dictionary component.",
                nameof(stage));
        }
    }

    private static Guid? RequireOptionalId(Guid? value, string paramName)
    {
        return value.HasValue ? DomainGuard.RequireId(value.Value, paramName) : null;
    }
}
