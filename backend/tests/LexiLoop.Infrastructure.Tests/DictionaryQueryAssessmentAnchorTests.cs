using System.Reflection;
using System.Runtime.ExceptionServices;
using LexiLoop.Application.Dictionary.Ai;
using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Infrastructure.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

public sealed class DictionaryQueryAssessmentAnchorTests
{
    private static readonly Guid German = Guid.NewGuid();
    private static readonly Guid English = Guid.NewGuid();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssessmentOwnsInventoryAndItsRevisionRegardlessOfComponentOrder(bool translationFirst)
    {
        var (root, inventory, translation) = Context();
        var job = new DictionaryQueryJob(root.Id, DictionaryQueryJobPurpose.Assessment,
            DictionaryAiStage.SenseInventory, DictionaryCoreCoverageDiagnosticsContract.SchemaVersion,
            null, null, inventory.WordLexemeId, DateTime.UtcNow);
        DictionaryComponentState[] states = translationFirst ? [translation, inventory] : [inventory, translation];

        var work = Create(root, job, states);

        Assert.Equal(DictionaryAiStage.SenseInventory, work.Stage);
        Assert.Equal(inventory.Id, work.ComponentStateId);
        Assert.Equal(inventory.ContentRevision, work.RequestedContentRevision);
        Assert.NotEqual(translation.ContentRevision, work.RequestedContentRevision);
        Assert.Equal(root.ReferenceLanguageId, work.ReferenceLanguageId);
        Assert.Equal(job.SchemaVersion, work.SchemaVersion);
        Assert.All(states, state => Assert.Equal(DictionaryComponentReviewStatus.Unreviewed, state.ReviewStatus));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssessmentWithoutInventoryCannotBorrowATranslationScope(bool emptyStates)
    {
        var (root, inventory, translation) = Context();
        var job = new DictionaryQueryJob(root.Id, DictionaryQueryJobPurpose.Assessment,
            DictionaryAiStage.SenseInventory, DictionaryCoreCoverageDiagnosticsContract.SchemaVersion,
            null, null, inventory.WordLexemeId, DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(() => Create(root, job, emptyStates ? [] : [translation]));
    }

    [Fact]
    public void TranslationCoreWorkKeepsItsTranslationScopeAndRevision()
    {
        var (root, _, translation) = Context();
        var job = new DictionaryQueryJob(root.Id, DictionaryQueryJobPurpose.Core,
            DictionaryAiStage.TranslationCompletion, DictionaryAiIdentityContract.Schema("translation_completion"),
            null, Guid.NewGuid(), translation.WordLexemeId, DateTime.UtcNow);

        var work = Create(root, job, [translation]);

        Assert.Equal(DictionaryAiStage.TranslationCompletion, work.Stage);
        Assert.Equal(translation.Id, work.ComponentStateId);
        Assert.Equal(translation.ContentRevision, work.RequestedContentRevision);
    }

    [Theory]
    [InlineData(DictionaryQueryJobPurpose.Discovery)]
    [InlineData(DictionaryQueryJobPurpose.Core)]
    public void DiscoveryAndColdCoreWorkDoNotRequireAComponentOwner(DictionaryQueryJobPurpose purpose)
    {
        var (root, _, _) = Context();
        var discovery = purpose == DictionaryQueryJobPurpose.Discovery;
        var job = new DictionaryQueryJob(root.Id, purpose,
            discovery ? DictionaryAiStage.QueryResolution : DictionaryAiStage.SenseInventory,
            discovery ? DictionaryQueryDiscoveryContract.SchemaVersion : DictionaryAiIdentityContract.Schema("sense_inventory"),
            discovery ? Guid.NewGuid() : null, discovery ? null : Guid.NewGuid(), null, DateTime.UtcNow);

        var work = Create(root, job, [], hasOwner: false);

        Assert.Equal(DictionaryAiStage.QueryResolution, work.Stage);
        Assert.Null(work.ComponentStateId);
        Assert.Null(work.RequestedContentRevision);
        Assert.Equal(root.NormalizedQueryText, work.NormalizedQueryText);
    }

    private static (DictionaryQueryOperation, DictionaryComponentState, DictionaryComponentState) Context()
    {
        var owner = new Word("machen", German).AddLexeme(Guid.NewGuid());
        var sense = owner.AddSense(German, "etwas tun");
        var inventory = new DictionaryComponentState(owner, DictionaryComponentType.SenseInventory,
            DictionaryComponentCoverageStatus.Missing, DictionaryComponentReviewStatus.Unreviewed,
            "de-verb-v1", contentRevision: 2);
        var translation = new DictionaryComponentState(owner, DictionaryComponentType.Translations,
            DictionaryComponentCoverageStatus.Missing, DictionaryComponentReviewStatus.Unreviewed,
            "de-verb-v1", sense, English, contentRevision: 9);
        var now = DateTime.UtcNow;
        return (new("machen", German, German, English, Guid.NewGuid(), "{}", now, now), inventory, translation);
    }

    private static DictionaryAiWorkItem Create(DictionaryQueryOperation root, DictionaryQueryJob job,
        DictionaryComponentState[] states, bool hasOwner = true)
    {
        try
        {
            return (DictionaryAiWorkItem)typeof(EfDictionaryAiRuntimeStore)
                .GetMethod("CreateQueryWorkItem", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [root, job, states, "regression:" + job.Id.ToString("N"), hasOwner])!;
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }
    }
}
