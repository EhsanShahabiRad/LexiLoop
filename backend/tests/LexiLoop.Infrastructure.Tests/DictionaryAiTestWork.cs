using System.Text.Json;
using LexiLoop.Application.Dictionary.Ai;

namespace LexiLoop.Infrastructure.Tests;

internal static class DictionaryAiTestWork
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static DictionaryAiStageWork Create(object request)
    {
        var node = JsonSerializer.SerializeToElement(request, request.GetType(), Json);
        var context = node.GetProperty("existingData");
        var owner = context.ValueKind == JsonValueKind.Object && context.TryGetProperty("lexeme", out var nested) ? nested : context;
        var lexemeRef = owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty("lexemeRef", out var reference)
            ? reference.GetString() : null;
        var scope = new DictionaryAiWorkScope(node.GetProperty("stage").GetString()!, node.GetProperty("schemaVersion").GetString()!,
            "de-verb-v1", node.GetProperty("queryText").GetString()!, node.GetProperty("queryLanguage").GetString()!,
            "de", "en", lexemeRef);
        return new(scope, new(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow.AddSeconds(120), DateTime.UtcNow.AddMinutes(3)),
            request, Guid.NewGuid());
    }

}
