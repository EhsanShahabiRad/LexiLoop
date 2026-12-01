using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryCorrectionProposalConfiguration : IEntityTypeConfiguration<DictionaryCorrectionProposal>
{
    public void Configure(EntityTypeBuilder<DictionaryCorrectionProposal> builder)
    {
        builder.ToTable("dictionary_correction_proposals", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_proposals_operation", "operation_kind IN ('sense_inventory', 'translation_completion', 'grammar_morphology', 'lexical_relations', 'pronunciation', 'core_coverage')");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_proposals_status", "status IN ('pending', 'approved', 'denied', 'applied', 'stale')");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_proposals_version", "capture_contract_version = 'lexiloop-correction-capture-v1'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_proposals_timestamps", "created_at_utc <= updated_at_utc");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_proposals_stale_state", "((status IN ('pending','approved','denied','applied') AND stale_at_utc IS NULL AND stale_reason_code IS NULL) OR (status = 'stale' AND stale_at_utc IS NOT NULL AND stale_reason_code IS NOT NULL AND stale_reason_code IN ('canonical_context_changed', 'profile_changed', 'owner_context_unavailable') AND created_at_utc <= stale_at_utc AND stale_at_utc <= updated_at_utc))");
            tableBuilder.HasCheckConstraint("CK_dcrp_review_version", "review_version BETWEEN 1 AND 65");
            tableBuilder.HasCheckConstraint("CK_dcrp_selected_review", "(status NOT IN ('approved','applied') OR selected_review_revision_id IS NOT NULL)");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_proposals_base_object", "jsonb_typeof(base_snapshot) = 'object'");
            tableBuilder.HasCheckConstraint("CK_dictionary_correction_proposals_base_size", "octet_length(base_snapshot::text) <= 131072");
        });
        builder.HasKey(proposal => proposal.Id);
        builder.Property(x => x.ReviewVersion).HasColumnName("review_version").HasColumnType("integer").HasDefaultValue(1).IsConcurrencyToken();
        builder.Property(x => x.SelectedReviewRevisionId).HasColumnName("selected_review_revision_id").HasColumnType("uuid");
        builder.HasIndex(x => new { x.Id, x.SelectedReviewRevisionId }).HasDatabaseName("IX_dcrp_selected_review");
        builder.HasOne<DictionaryCorrectionReviewRevision>().WithMany()
            .HasForeignKey(x => new { x.Id, x.SelectedReviewRevisionId }).HasPrincipalKey(x => new { x.ProposalId, x.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dcrp_selected");
        builder.Navigation(x => x.ReviewEvents).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Property(proposal => proposal.Id).HasColumnName("id").HasColumnType(EntityConfigurationConstants.Uuid).ValueGeneratedNever();
        builder.Property(proposal => proposal.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(proposal => proposal.ReferenceLanguageId).HasColumnName("reference_language_id").HasColumnType(EntityConfigurationConstants.Uuid).IsRequired();
        builder.Property(proposal => proposal.OperationKind).HasColumnName("operation_kind").HasColumnType(EntityConfigurationConstants.Text).HasConversion(DictionaryCorrectionEnumConversions.OperationKind).IsRequired();
        builder.Property(proposal => proposal.Status).HasColumnName("status").HasColumnType(EntityConfigurationConstants.Text).HasConversion(DictionaryCorrectionEnumConversions.Status).IsRequired();
        builder.Property(proposal => proposal.CaptureContractVersion).HasColumnName("capture_contract_version").HasColumnType(EntityConfigurationConstants.Text).IsRequired();
        builder.Property(proposal => proposal.BaseSnapshot).HasColumnName("base_snapshot").HasColumnType(EntityConfigurationConstants.Jsonb).IsRequired();
        builder.Property(proposal => proposal.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(proposal => proposal.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone).IsRequired();
        builder.Property(proposal => proposal.StaleAtUtc).HasColumnName("stale_at_utc").HasColumnType(EntityConfigurationConstants.TimestampWithTimeZone);
        builder.Property(proposal => proposal.StaleReasonCode).HasColumnName("stale_reason_code").HasColumnType(EntityConfigurationConstants.Text).HasConversion(DictionaryCorrectionEnumConversions.StaleReason);

        builder.HasIndex(proposal => new { proposal.WordLexemeId, proposal.ReferenceLanguageId, proposal.OperationKind })
            .IsUnique().HasFilter("\"status\" IN ('pending','approved')").HasDatabaseName("UX_dictionary_correction_proposals_pending_scope");
        builder.HasIndex(proposal => new { proposal.Status, proposal.CreatedAtUtc, proposal.Id })
            .HasDatabaseName("IX_dictionary_correction_proposals_status_created");
        builder.HasIndex(proposal => new { proposal.WordLexemeId, proposal.ReferenceLanguageId, proposal.Status })
            .HasDatabaseName("IX_dictionary_correction_proposals_owner_status");

        builder.HasOne<WordLexeme>().WithMany().HasForeignKey(proposal => proposal.WordLexemeId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dictionary_correction_proposals_lexeme");
        builder.HasOne<Language>().WithMany().HasForeignKey(proposal => proposal.ReferenceLanguageId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dictionary_correction_proposals_reference_language");
        builder.Navigation(proposal => proposal.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
