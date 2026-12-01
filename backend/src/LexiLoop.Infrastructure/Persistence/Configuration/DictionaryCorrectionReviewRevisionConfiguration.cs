using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryCorrectionReviewRevisionConfiguration : IEntityTypeConfiguration<DictionaryCorrectionReviewRevision>
{
    public void Configure(EntityTypeBuilder<DictionaryCorrectionReviewRevision> builder)
    {
        builder.ToTable("dictionary_correction_review_revisions", t =>
        {
            t.HasCheckConstraint("CK_dcrr_number", "revision_number BETWEEN 1 AND 16");
            t.HasCheckConstraint("CK_dcrr_version", "patch_contract_version = 'lexiloop-correction-review-v1'");
            t.HasCheckConstraint("CK_dcrr_base_object", "jsonb_typeof(base_snapshot) = 'object'");
            t.HasCheckConstraint("CK_dcrr_base_size", "octet_length(base_snapshot::text) <= 131072");
            t.HasCheckConstraint("CK_dcrr_patch_object", "jsonb_typeof(patch_payload) = 'object'");
            t.HasCheckConstraint("CK_dcrr_patch_size", "octet_length(patch_payload::text) <= 65536");
            t.HasCheckConstraint("CK_dcrr_actor", "(actor_kind IN ('windows_sid','authenticated_user') AND char_length(actor_id) BETWEEN 1 AND 256 AND actor_id = btrim(actor_id) AND actor_id !~ '[[:cntrl:]]' AND (actor_kind <> 'windows_sid' OR actor_id ~ '^S-1-[0-9-]+$'))");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
        builder.Property(x => x.ProposalId).HasColumnName("proposal_id").HasColumnType("uuid").IsRequired();
        builder.Property(x => x.ObservationRevisionId).HasColumnName("observation_revision_id").HasColumnType("uuid").IsRequired();
        builder.Property(x => x.RevisionNumber).HasColumnName("revision_number").HasColumnType("integer").IsRequired();
        builder.Property(x => x.PatchContractVersion).HasColumnName("patch_contract_version").HasColumnType("text").IsRequired();
        builder.Property(x => x.BaseSnapshot).HasColumnName("base_snapshot").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.PatchPayload).HasColumnName("patch_payload").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ActorKind).HasColumnName("actor_kind").HasColumnType("text").HasConversion(DictionaryCorrectionEnumConversions.ReviewerKind).IsRequired();
        builder.Property(x => x.ActorId).HasColumnName("actor_id").HasColumnType("text").IsRequired();
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.HasIndex(x => new { x.ProposalId, x.RevisionNumber }).IsUnique().HasDatabaseName("UX_dcrr_proposal_revision");
        builder.HasAlternateKey(x => new { x.ProposalId, x.Id }).HasName("AK_dcrr_owner");
        builder.HasIndex(x => new { x.ProposalId, x.ObservationRevisionId }).HasDatabaseName("IX_dcrr_observation");
        builder.HasOne<DictionaryCorrectionProposal>().WithMany().HasForeignKey(x => x.ProposalId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dcrr_proposal");
        builder.HasOne<DictionaryCorrectionProposalRevision>().WithMany()
            .HasForeignKey(x => new { x.ProposalId, x.ObservationRevisionId })
            .HasPrincipalKey(x => new { x.ProposalId, x.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_dcrr_observation");
    }
}
