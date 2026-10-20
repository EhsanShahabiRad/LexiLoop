using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class PartOfSpeechConfiguration : IEntityTypeConfiguration<PartOfSpeech>
{
    public void Configure(EntityTypeBuilder<PartOfSpeech> builder)
    {
        builder.ToTable("parts_of_speech");
        builder.HasKey(partOfSpeech => partOfSpeech.Id);

        builder.Property(partOfSpeech => partOfSpeech.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(partOfSpeech => partOfSpeech.Code).HasColumnName("code").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(partOfSpeech => partOfSpeech.Name).HasColumnName("name").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(partOfSpeech => partOfSpeech.SortOrder).HasColumnName("sort_order").IsRequired();
        builder.Property(partOfSpeech => partOfSpeech.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(partOfSpeech => partOfSpeech.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(partOfSpeech => partOfSpeech.Code).IsUnique();

        builder.HasData(
            CreateSeed(SeedData.AdjectivePartOfSpeechId, "adjective", "Adjective", 1),
            CreateSeed(SeedData.AdverbPartOfSpeechId, "adverb", "Adverb", 2),
            CreateSeed(SeedData.InterjectionPartOfSpeechId, "interjection", "Interjection", 3),
            CreateSeed(SeedData.NumeralPartOfSpeechId, "numeral", "Numeral", 4),
            CreateSeed(SeedData.PronounPartOfSpeechId, "pronoun", "Pronoun", 5),
            CreateSeed(SeedData.NounPartOfSpeechId, "noun", "Noun", 6),
            CreateSeed(SeedData.VerbPartOfSpeechId, "verb", "Verb", 7),
            CreateSeed(SeedData.AdpositionPartOfSpeechId, "adposition", "Adposition", 8),
            CreateSeed(SeedData.FunctionWordPartOfSpeechId, "function_word", "Function word", 9),
            CreateSeed(SeedData.PhrasePartOfSpeechId, "phrase", "Phrase", 10));
    }

    private static object CreateSeed(Guid id, string code, string name, int sortOrder)
    {
        return new
        {
            Id = id,
            Code = code,
            Name = name,
            SortOrder = sortOrder,
            CreatedAtUtc = SeedData.SeededAtUtc,
            UpdatedAtUtc = SeedData.SeededAtUtc
        };
    }
}
