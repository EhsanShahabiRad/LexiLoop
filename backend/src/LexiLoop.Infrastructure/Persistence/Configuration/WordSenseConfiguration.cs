using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class WordSenseConfiguration : IEntityTypeConfiguration<WordSense>
{
    public void Configure(EntityTypeBuilder<WordSense> builder)
    {
        builder.ToTable("word_senses");

        builder.HasKey(sense => sense.Id);

        builder.Property(sense => sense.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(sense => sense.WordId).HasColumnName("word_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(sense => sense.PartOfSpeechId).HasColumnName("part_of_speech_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(sense => sense.DefinitionLanguageId).HasColumnName("definition_language_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(sense => sense.DefinitionText).HasColumnName("definition_text");
        builder.Property(sense => sense.NormalizedDefinitionText).HasColumnName("normalized_definition_text");
        builder.Property(sense => sense.UsageNote).HasColumnName("usage_note");
        builder.Property(sense => sense.RegisterLabel).HasColumnName("register_label").HasMaxLength(80);
        builder.Property(sense => sense.DomainLabel).HasColumnName("domain_label").HasMaxLength(120);
        builder.Property(sense => sense.SenseKey).HasColumnName("sense_key").HasMaxLength(240);
        builder.Property(sense => sense.DisplayOrder).HasColumnName("display_order").HasDefaultValue(0).IsRequired();
        builder.Property(sense => sense.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(sense => sense.ImportBatchId).HasColumnName("import_batch_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(sense => sense.SourceEntryId).HasColumnName("source_entry_id").HasMaxLength(240);
        builder.Property(sense => sense.SourceSenseId).HasColumnName("source_sense_id").HasMaxLength(240);
        builder.Property(sense => sense.SourceUrl).HasColumnName("source_url");
        builder.Property(sense => sense.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(sense => sense.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasMany(sense => sense.Translations)
            .WithOne()
            .HasForeignKey(translation => translation.SenseId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(sense => sense.ExampleSentences)
            .WithOne()
            .HasForeignKey(example => example.SenseId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(sense => sense.Translations).HasField("_translations").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(sense => sense.ExampleSentences).HasField("_exampleSentences").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(sense => new { sense.WordId, sense.DisplayOrder });
        builder.HasIndex(sense => new { sense.WordId, sense.PartOfSpeechId, sense.SenseKey });
        builder.HasIndex(sense => new { sense.SourceId, sense.SourceEntryId, sense.SourceSenseId })
            .IsUnique()
            .HasFilter("source_id IS NOT NULL AND source_entry_id IS NOT NULL AND source_sense_id IS NOT NULL");

        builder.HasOne<Word>().WithMany(word => word.Senses).HasForeignKey(sense => sense.WordId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PartOfSpeech>().WithMany().HasForeignKey(sense => sense.PartOfSpeechId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Language>().WithMany().HasForeignKey(sense => sense.DefinitionLanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(sense => sense.SourceId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<DictionaryImportBatch>().WithMany().HasForeignKey(sense => sense.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
    }
}
