using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class MeaningConfiguration : IEntityTypeConfiguration<Meaning>
{
    public void Configure(EntityTypeBuilder<Meaning> builder)
    {
        builder.ToTable("meanings");

        builder.HasKey(meaning => meaning.Id);

        builder.Property(meaning => meaning.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(meaning => meaning.WordId)
            .HasColumnName("word_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(meaning => meaning.SourceLanguageId)
            .HasColumnName("source_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(meaning => meaning.PartOfSpeechId)
            .HasColumnName("part_of_speech_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(meaning => meaning.MeaningText)
            .HasColumnName("meaning_text")
            .IsRequired();

        builder.Property(meaning => meaning.NormalizedMeaning)
            .HasColumnName("normalized_meaning")
            .IsRequired();

        builder.Property(meaning => meaning.TargetLanguageId)
            .HasColumnName("target_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(meaning => meaning.UsageNote)
            .HasColumnName("usage_note");

        builder.Property(meaning => meaning.SourceProvider)
            .HasColumnName("source_provider")
            .HasMaxLength(80);

        builder.Property(meaning => meaning.ProviderReference)
            .HasColumnName("provider_reference");

        builder.Property(meaning => meaning.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(meaning => meaning.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasMany(meaning => meaning.ExampleSentences)
            .WithOne()
            .HasForeignKey(exampleSentence => exampleSentence.MeaningId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(meaning => meaning.ExampleSentences)
            .HasField("_exampleSentences")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(meaning => new
            {
                meaning.WordId,
                meaning.TargetLanguageId,
                meaning.NormalizedMeaning,
                meaning.PartOfSpeechId
            })
            .IsUnique();

        builder.HasOne<Word>()
            .WithMany()
            .HasForeignKey(meaning => meaning.WordId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(meaning => meaning.SourceLanguageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(meaning => meaning.TargetLanguageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PartOfSpeech>()
            .WithMany()
            .HasForeignKey(meaning => meaning.PartOfSpeechId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
