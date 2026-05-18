using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class ExampleSentenceConfiguration : IEntityTypeConfiguration<ExampleSentence>
{
    public void Configure(EntityTypeBuilder<ExampleSentence> builder)
    {
        builder.ToTable("example_sentences");

        builder.HasKey(exampleSentence => exampleSentence.Id);

        builder.Property(exampleSentence => exampleSentence.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(exampleSentence => exampleSentence.MeaningId)
            .HasColumnName("meaning_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(exampleSentence => exampleSentence.SourceLanguageId)
            .HasColumnName("source_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(exampleSentence => exampleSentence.TargetLanguageId)
            .HasColumnName("target_language_id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .IsRequired();

        builder.Property(exampleSentence => exampleSentence.SourceSentence)
            .HasColumnName("source_sentence")
            .IsRequired();

        builder.Property(exampleSentence => exampleSentence.TranslatedSentence)
            .HasColumnName("translated_sentence")
            .IsRequired();

        builder.Property(exampleSentence => exampleSentence.DifficultyLevel)
            .HasColumnName("difficulty_level")
            .HasMaxLength(20);

        builder.Property(exampleSentence => exampleSentence.Note)
            .HasColumnName("note");

        builder.Property(exampleSentence => exampleSentence.SourceProvider)
            .HasColumnName("source_provider")
            .HasMaxLength(80);

        builder.Property(exampleSentence => exampleSentence.ProviderReference)
            .HasColumnName("provider_reference");

        builder.Property(exampleSentence => exampleSentence.SortOrder)
            .HasColumnName("sort_order")
            .HasDefaultValue(0)
            .IsRequired();

        builder.Property(exampleSentence => exampleSentence.CreatedAtUtc)
            .HasColumnName("created_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.Property(exampleSentence => exampleSentence.UpdatedAtUtc)
            .HasColumnName("updated_at_utc")
            .HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone)
            .IsRequired();

        builder.HasOne<Meaning>()
            .WithMany(meaning => meaning.ExampleSentences)
            .HasForeignKey(exampleSentence => exampleSentence.MeaningId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(exampleSentence => exampleSentence.SourceLanguageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(exampleSentence => exampleSentence.TargetLanguageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
