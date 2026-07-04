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

        builder.Property(exampleSentence => exampleSentence.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(exampleSentence => exampleSentence.SenseId).HasColumnName("sense_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(exampleSentence => exampleSentence.SenseTranslationId).HasColumnName("sense_translation_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(exampleSentence => exampleSentence.SourceLanguageId).HasColumnName("source_language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(exampleSentence => exampleSentence.SourceSentence).HasColumnName("source_sentence").IsRequired();
        builder.Property(exampleSentence => exampleSentence.NormalizedSourceSentence).HasColumnName("normalized_source_sentence").IsRequired();
        builder.Property(exampleSentence => exampleSentence.TargetLanguageId).HasColumnName("target_language_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(exampleSentence => exampleSentence.TranslatedSentence).HasColumnName("translated_sentence");
        builder.Property(exampleSentence => exampleSentence.NormalizedTranslatedSentence).HasColumnName("normalized_translated_sentence");
        builder.Property(exampleSentence => exampleSentence.DifficultyLevel).HasColumnName("difficulty_level").HasMaxLength(20);
        builder.Property(exampleSentence => exampleSentence.Note).HasColumnName("note");
        builder.Property(exampleSentence => exampleSentence.DisplayOrder).HasColumnName("display_order").HasDefaultValue(0).IsRequired();
        builder.Property(exampleSentence => exampleSentence.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(exampleSentence => exampleSentence.ImportBatchId).HasColumnName("import_batch_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(exampleSentence => exampleSentence.SourceExampleId).HasColumnName("source_example_id").HasMaxLength(240);
        builder.Property(exampleSentence => exampleSentence.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(exampleSentence => exampleSentence.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(exampleSentence => new { exampleSentence.SenseId, exampleSentence.NormalizedSourceSentence, exampleSentence.TargetLanguageId });
        builder.HasIndex(exampleSentence => exampleSentence.SenseTranslationId);

        builder.HasOne<WordSense>().WithMany(sense => sense.ExampleSentences).HasForeignKey(exampleSentence => exampleSentence.SenseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<SenseTranslation>().WithMany().HasForeignKey(exampleSentence => exampleSentence.SenseTranslationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Language>().WithMany().HasForeignKey(exampleSentence => exampleSentence.SourceLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Language>().WithMany().HasForeignKey(exampleSentence => exampleSentence.TargetLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(exampleSentence => exampleSentence.SourceId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<DictionaryImportBatch>().WithMany().HasForeignKey(exampleSentence => exampleSentence.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
    }
}
