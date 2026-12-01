using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryCorrectionProposalRevisionConfiguration : IEntityTypeConfiguration<DictionaryCorrectionProposalRevision>
{
    public void Configure(EntityTypeBuilder<DictionaryCorrectionProposalRevision> builder)
    {
        builder.ToTable("dictionary_correction_proposal_revisions", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_number", "revision_number BETWEEN 1 AND 4");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_payload_object", "jsonb_typeof(proposal_payload) = 'object'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_payload_size", "octet_length(proposal_payload::text) <= 65536");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_provider", "provider_id ~ '^[A-Za-z][A-Za-z0-9_.-]{0,63}$'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_model", "configured_model ~ '^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_returned_model", "(returned_model IS NULL OR returned_model ~ '^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$')");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_prompt", "prompt_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_schema", "provider_schema_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_profile", "profile_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_revisions_limits", "limits_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
        });
        builder.HasKey(revision => revision.Id);
        builder.HasAlternateKey(revision => new { revision.ProposalId, revision.Id }).HasName("AK_dcr_observation_owner");

        builder.Property(revision => revision.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(revision => revision.ProposalId).HasColumnName("proposal_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(revision => revision.RevisionNumber).HasColumnName("revision_number").HasColumnType("integer").IsRequired();
        builder.Property(revision => revision.CaptureId).HasColumnName("capture_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(revision => revision.OriginWorkItemId).HasColumnName("origin_work_item_id").HasColumnType(EntityConfigurationConstants.Uuid);
        builder.Property(revision => revision.ProposalPayload).HasColumnName("proposal_payload").HasColumnType(EntityConfigurationConstants.Jsonb).IsRequired();
        builder.Property(revision => revision.ProviderId).HasColumnName("provider_id").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(revision => revision.ConfiguredModel).HasColumnName("configured_model").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(revision => revision.ReturnedModel).HasColumnName("returned_model").HasColumnType(EntityConfigurationConstants.Text);
        builder.Property(revision => revision.PromptVersion).HasColumnName("prompt_version").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(revision => revision.ProviderSchemaVersion).HasColumnName("provider_schema_version").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(revision => revision.ProfileVersion).HasColumnName("profile_version").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(revision => revision.LimitsVersion).HasColumnName("limits_version").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(revision => revision.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();

        builder.HasIndex(revision => new { revision.ProposalId, revision.RevisionNumber })
            .IsUnique().HasDatabaseName("UX_dictionary_correction_revisions_proposal_revision");
        builder.HasIndex(revision => revision.CaptureId).IsUnique()
            .HasDatabaseName("UX_dictionary_correction_revisions_capture");
        builder.HasIndex(revision => revision.OriginWorkItemId).HasDatabaseName("IX_dictionary_correction_revisions_work");

        builder.HasOne(revision => revision.Proposal).WithMany(proposal => proposal.Revisions)
            .HasForeignKey(revision => revision.ProposalId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_dictionary_correction_revisions_proposal");
        builder.HasOne<DictionaryAiWorkItem>().WithMany().HasForeignKey(revision => revision.OriginWorkItemId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_dictionary_correction_revisions_work");
    }
}
