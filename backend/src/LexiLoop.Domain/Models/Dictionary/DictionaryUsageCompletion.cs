using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class WordSense
{
    public void CompleteMissingUsage(string usageNote,string featuresJson,Guid sourceId,DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc,nameof(nowUtc));
        DomainGuard.RequireId(sourceId,nameof(sourceId));
        var note=DomainGuard.RequireText(usageNote,nameof(usageNote));
        if(UsageNote is not null&&UsageNote!=note)throw new InvalidOperationException("Existing usage requires explicit review.");
        UsageNote=note;FeaturesJson=DomainGuard.RequireText(featuresJson,nameof(featuresJson));
        SourceId??=sourceId;UpdatedAtUtc=nowUtc;
    }
}
public partial class SenseTranslation
{
    public void CompleteMissingUsage(string usageNote,string featuresJson,Guid sourceId,DateTime nowUtc)
    {
        DomainGuard.RequireUtc(nowUtc,nameof(nowUtc));
        DomainGuard.RequireId(sourceId,nameof(sourceId));
        var note=DomainGuard.RequireText(usageNote,nameof(usageNote));
        if(UsageNote is not null&&UsageNote!=note)throw new InvalidOperationException("Existing usage requires explicit review.");
        UsageNote=note;FeaturesJson=DomainGuard.RequireText(featuresJson,nameof(featuresJson));
        SourceId??=sourceId;UpdatedAtUtc=nowUtc;
    }
}
