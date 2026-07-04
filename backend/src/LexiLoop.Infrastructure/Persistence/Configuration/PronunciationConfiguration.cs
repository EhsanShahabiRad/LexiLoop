using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class PronunciationConfiguration : IEntityTypeConfiguration<Pronunciation>
{
    public void Configure(EntityTypeBuilder<Pronunciation> builder)
    {
        builder.ToTable("pronunciations");

        builder.HasKey(pronunciation => pronunciation.Id);

        builder.Property(pronunciation => pronunciation.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(pronunciation => pronunciation.WordId).HasColumnName("word_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(pronunciation => pronunciation.SenseId).HasColumnName("sense_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(pronunciation => pronunciation.LanguageId).HasColumnName("language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(pronunciation => pronunciation.Text).HasColumnName("text").HasMaxLength(200).IsRequired();
        builder.Property(pronunciation => pronunciation.NormalizedText).HasColumnName("normalized_text").HasMaxLength(200).IsRequired();
        builder.Property(pronunciation => pronunciation.Ipa).HasColumnName("ipa").HasMaxLength(200);
        builder.Property(pronunciation => pronunciation.Accent).HasColumnName("accent").HasMaxLength(80);
        builder.Property(pronunciation => pronunciation.Region).HasColumnName("region").HasMaxLength(80);
        builder.Property(pronunciation => pronunciation.AudioUrl).HasColumnName("audio_url");
        builder.Property(pronunciation => pronunciation.AudioFormat).HasColumnName("audio_format").HasMaxLength(40);
        builder.Property(pronunciation => pronunciation.AudioAssetId).HasColumnName("audio_asset_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(pronunciation => pronunciation.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(pronunciation => pronunciation.ImportBatchId).HasColumnName("import_batch_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(pronunciation => pronunciation.SourcePronunciationId).HasColumnName("source_pronunciation_id").HasMaxLength(240);
        builder.Property(pronunciation => pronunciation.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(pronunciation => pronunciation.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(pronunciation => new { pronunciation.WordId, pronunciation.NormalizedText, pronunciation.Ipa });
        builder.HasIndex(pronunciation => new { pronunciation.LanguageId, pronunciation.NormalizedText });

        builder.HasOne<Word>().WithMany(word => word.Pronunciations).HasForeignKey(pronunciation => pronunciation.WordId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WordSense>().WithMany().HasForeignKey(pronunciation => pronunciation.SenseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Language>().WithMany().HasForeignKey(pronunciation => pronunciation.LanguageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(pronunciation => pronunciation.SourceId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<DictionaryImportBatch>().WithMany().HasForeignKey(pronunciation => pronunciation.ImportBatchId).OnDelete(DeleteBehavior.SetNull);
    }
}
