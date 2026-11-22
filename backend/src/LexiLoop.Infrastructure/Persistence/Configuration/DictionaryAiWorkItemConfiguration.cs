using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryAiWorkItemConfiguration : IEntityTypeConfiguration<DictionaryAiWorkItem>
{
    public void Configure(EntityTypeBuilder<DictionaryAiWorkItem> builder)
    {
        builder.ToTable("dictionary_ai_work_items", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_dictionary_ai_work_items_attempt_count_non_negative",
                "\"attempt_count\" >= 0");
        });

        builder.HasKey(workItem => workItem.Id);

        builder.Property(workItem => workItem.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(workItem => workItem.OperationKey).HasColumnName("operation_key").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(workItem => workItem.Stage).HasColumnName("stage").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.DictionaryAiStageConverter).IsRequired();
        builder.Property(workItem => workItem.Status).HasColumnName("status").HasColumnType(EntityConfigurationConstants.Text).HasConversion(EnumConversions.DictionaryAiWorkStatusConverter).IsRequired();
        builder.Property(workItem => workItem.ComponentStateId).HasColumnName("component_state_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(workItem => workItem.LearningLanguageId).HasColumnName("learning_language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(workItem => workItem.ReferenceLanguageId).HasColumnName("reference_language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(workItem => workItem.QueryLanguageId).HasColumnName("query_language_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(workItem => workItem.NormalizedQueryText).HasColumnName("normalized_query_text").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(workItem => workItem.RequestedContentRevision).HasColumnName("requested_content_revision");
        builder.Property(workItem => workItem.SchemaVersion).HasColumnName("schema_version").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(workItem => workItem.CompletenessProfileVersion).HasColumnName("completeness_profile_version").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(workItem => workItem.ProviderSourceId).HasColumnName("provider_source_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(workItem => workItem.LeaseToken).HasColumnName("lease_token").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(workItem => workItem.LeaseExpiresAtUtc).HasColumnName("lease_expires_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(workItem => workItem.AttemptCount).HasColumnName("attempt_count").IsRequired();
        builder.Property(workItem => workItem.LastFailureCode).HasColumnName("last_failure_code").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(workItem => workItem.StartedAtUtc).HasColumnName("started_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(workItem => workItem.CompletedAtUtc).HasColumnName("completed_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(workItem => workItem.RetentionExpiresAtUtc).HasColumnName("retention_expires_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(workItem => workItem.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(workItem => workItem.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(workItem => workItem.OperationKey)
            .IsUnique()
            .HasFilter("\"status\" IN ('pending', 'in_progress')");
        builder.HasIndex(workItem => new { workItem.Status, workItem.LeaseExpiresAtUtc });
        builder.HasIndex(workItem => new { workItem.ComponentStateId, workItem.Status });
        builder.HasIndex(workItem => new { workItem.Stage, workItem.Status });
        builder.HasIndex(workItem => workItem.RetentionExpiresAtUtc);

        builder.HasOne(workItem => workItem.ComponentState)
            .WithMany()
            .HasForeignKey(workItem => workItem.ComponentStateId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(workItem => workItem.LearningLanguageId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(workItem => workItem.ReferenceLanguageId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(workItem => workItem.QueryLanguageId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DictionarySource>()
            .WithMany()
            .HasForeignKey(workItem => workItem.ProviderSourceId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
