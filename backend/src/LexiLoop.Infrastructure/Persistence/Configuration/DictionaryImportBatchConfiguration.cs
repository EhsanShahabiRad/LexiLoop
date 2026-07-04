using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryImportBatchConfiguration : IEntityTypeConfiguration<DictionaryImportBatch>
{
    public void Configure(EntityTypeBuilder<DictionaryImportBatch> builder)
    {
        builder.ToTable("dictionary_import_batches");

        builder.HasKey(batch => batch.Id);

        builder.Property(batch => batch.Id)
            .HasColumnName("id")
            .HasColumnType(EntityConfigurationConstants.Uuid)
            .ValueGeneratedNever();

        builder.Property(batch => batch.SourceId).HasColumnName("source_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(batch => batch.SourceFileName).HasColumnName("source_file_name");
        builder.Property(batch => batch.SourceFileHash).HasColumnName("source_file_hash").HasMaxLength(128);
        builder.Property(batch => batch.Status).HasColumnName("status").HasMaxLength(30).HasConversion(EnumConversions.DictionaryImportStatusConverter).IsRequired();
        builder.Property(batch => batch.StartedAtUtc).HasColumnName("started_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(batch => batch.CompletedAtUtc).HasColumnName("completed_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(batch => batch.ImportedEntryCount).HasColumnName("imported_entry_count").HasDefaultValue(0).IsRequired();
        builder.Property(batch => batch.SkippedEntryCount).HasColumnName("skipped_entry_count").HasDefaultValue(0).IsRequired();
        builder.Property(batch => batch.ErrorCount).HasColumnName("error_count").HasDefaultValue(0).IsRequired();
        builder.Property(batch => batch.ErrorMessage).HasColumnName("error_message");
        builder.Property(batch => batch.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(batch => new { batch.SourceId, batch.SourceFileHash });

        builder.HasOne<DictionarySource>()
            .WithMany()
            .HasForeignKey(batch => batch.SourceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
