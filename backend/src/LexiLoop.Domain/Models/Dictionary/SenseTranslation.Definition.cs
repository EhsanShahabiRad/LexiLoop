using LexiLoop.Domain.Models.Common;

namespace LexiLoop.Domain.Models.Dictionary;

public partial class SenseTranslation
{
    public string? ReferenceDefinitionText { get; private set; }
    public Guid? ReferenceDefinitionSourceId { get; private set; }

    public void CompleteMissingReferenceDefinition(string text, Guid sourceId, DateTime now)
    {
        var value=DictionaryText.Identity(text,nameof(text));
        if(value.Length>512 || value.Any(char.IsControl)) throw new ArgumentException("A translation definition must contain at most 512 characters and no controls.",nameof(text));
        DomainGuard.RequireId(sourceId,nameof(sourceId));
        if(now.Kind!=DateTimeKind.Utc) throw new ArgumentException("A UTC timestamp is required.",nameof(now));
        if(ReferenceDefinitionText is not null)
        {
            if(ReferenceDefinitionText!=value) throw new InvalidOperationException("An accepted translation definition cannot be replaced implicitly.");
            return;
        }
        ReferenceDefinitionText=value; ReferenceDefinitionSourceId=sourceId; UpdatedAtUtc=now;
    }
}
