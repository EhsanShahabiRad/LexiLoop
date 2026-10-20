namespace LexiLoop.Infrastructure.Persistence.Configuration;

internal static class SeedData
{
    public static readonly Guid EnglishLanguageId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid GermanLanguageId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static readonly Guid NounPartOfSpeechId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    public static readonly Guid VerbPartOfSpeechId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    public static readonly Guid AdjectivePartOfSpeechId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3");
    public static readonly Guid AdverbPartOfSpeechId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4");
    public static readonly Guid InterjectionPartOfSpeechId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    public static readonly Guid NumeralPartOfSpeechId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2");
    public static readonly Guid PronounPartOfSpeechId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3");
    public static readonly Guid AdpositionPartOfSpeechId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb4");
    public static readonly Guid FunctionWordPartOfSpeechId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb5");
    public static readonly Guid PhrasePartOfSpeechId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb6");

    public static readonly DateTime SeededAtUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
}
