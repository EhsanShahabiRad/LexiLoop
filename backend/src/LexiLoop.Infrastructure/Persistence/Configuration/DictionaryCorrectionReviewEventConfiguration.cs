using LexiLoop.Domain.Models.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryCorrectionReviewEventConfiguration : IEntityTypeConfiguration<DictionaryCorrectionReviewEvent>
{
    public void Configure(EntityTypeBuilder<DictionaryCorrectionReviewEvent> builder)
    {
        builder.ToTable("dictionary_correction_review_events", t =>
        {
            t.HasCheckConstraint("CK_dcre_action", "action IN ('edited','approved','denied','applied','stale')");
            t.HasCheckConstraint("CK_dcre_versions", "(expected_version BETWEEN 1 AND 64 AND result_version = expected_version + 1 AND result_version <= 65)");
            t.HasCheckConstraint("CK_dcre_actor", "(char_length(actor_id) BETWEEN 1 AND 256 AND actor_id = btrim(actor_id) AND actor_id !~ '[[:cntrl:]]' AND ((actor_kind IN ('windows_sid','authenticated_user') AND (actor_kind <> 'windows_sid' OR actor_id ~ '^S-1-[0-9-]+$')) OR (actor_kind = 'system' AND actor_id = 'lexiloop-correction-store' AND action = 'stale')))");
            t.HasCheckConstraint("CK_dcre_reason", "((reason IS NULL OR (char_length(reason) <= 2048 AND char_length(btrim(reason)) >= 1)) AND (action <> 'denied' OR reason IS NOT NULL))");
            t.HasCheckConstraint("CK_dcre_audit_shape", "((action = 'applied' AND review_revision_id IS NOT NULL AND applied_audit IS NOT NULL AND jsonb_typeof(applied_audit) = 'object') OR (action <> 'applied' AND applied_audit IS NULL))");
            t.HasCheckConstraint("CK_dcre_audit_size", "(applied_audit IS NULL OR octet_length(applied_audit::text) <= 262144)");
            t.HasCheckConstraint("CK_dcre_review", "(action NOT IN ('edited','approved','applied') OR review_revision_id IS NOT NULL)");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever();
        builder.Property(x => x.ProposalId).HasColumnName("proposal_id").HasColumnType("uuid").IsRequired();
        builder.Property(x => x.ReviewRevisionId).HasColumnName("review_revision_id").HasColumnType("uuid");
        builder.Property(x => x.CommandId).HasColumnName("command_id").HasColumnType("uuid").IsRequired();
        builder.Property(x => x.Action).HasColumnName("action").HasColumnType("text").HasConversion(DictionaryCorrectionEnumConversions.ReviewAction).IsRequired();
        builder.Property(x => x.ExpectedVersion).HasColumnName("expected_version").HasColumnType("integer").IsRequired();
        builder.Property(x => x.ResultVersion).HasColumnName("result_version").HasColumnType("integer").IsRequired();
        builder.Property(x => x.ActorKind).HasColumnName("actor_kind").HasColumnType("text").HasConversion(DictionaryCorrectionEnumConversions.ReviewerKind).IsRequired();
        builder.Property(x => x.ActorId).HasColumnName("actor_id").HasColumnType("text").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasColumnType("text");
        builder.Property(x => x.AppliedAudit).HasColumnName("applied_audit").HasColumnType("jsonb");
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.HasIndex(x => x.CommandId).IsUnique().HasDatabaseName("UX_dcre_command");
        builder.HasIndex(x => new { x.ProposalId, x.ResultVersion }).IsUnique().HasDatabaseName("UX_dcre_proposal_version");
        builder.HasIndex(x => new { x.ProposalId, x.CreatedAtUtc, x.Id }).HasDatabaseName("IX_dcre_history");
        builder.HasIndex(x => new { x.ProposalId, x.ReviewRevisionId }).HasDatabaseName("IX_dcre_review");
        builder.HasOne<DictionaryCorrectionProposal>().WithMany(x => x.ReviewEvents).HasForeignKey(x => x.ProposalId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dcre_proposal");
        builder.HasOne<DictionaryCorrectionReviewRevision>().WithMany()
            .HasForeignKey(x => new { x.ProposalId, x.ReviewRevisionId })
            .HasPrincipalKey(x => new { x.ProposalId, x.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_dcre_review");
    }
}
