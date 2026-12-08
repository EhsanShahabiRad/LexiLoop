using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryQueryPageConfiguration : IEntityTypeConfiguration<DictionaryQueryPage>
{
    public void Configure(EntityTypeBuilder<DictionaryQueryPage> builder)
    {
        builder.ToTable("dictionary_query_pages", table =>
        {
            table.HasCheckConstraint("CK_dqp_page", "page_number BETWEEN 1 AND 16 AND page_reference = 'page_' || page_number::text");
            table.HasCheckConstraint("CK_dqp_state", "state IN ('pending', 'running', 'committed', 'failed')");
            table.HasCheckConstraint("CK_dqp_kind", "page_kind IN ('discovery', 'verb_core')");
            table.HasCheckConstraint("CK_dqp_count", "candidate_count >= 0 AND duplicate_count >= 0 AND candidate_count + duplicate_count <= 4 AND (state <> 'committed' OR (page_kind = 'discovery' AND ((continuation = 'more' AND candidate_count = 4 AND duplicate_count = 0) OR (continuation = 'exhausted' AND (candidate_count > 0 OR duplicate_count = 0)))) OR (page_kind = 'verb_core' AND ((continuation = 'more' AND candidate_count + duplicate_count > 0) OR continuation = 'exhausted')))");
            table.HasCheckConstraint("CK_dqp_commit", "((state = 'committed' AND committed_at_utc IS NOT NULL AND committed_at_utc >= created_at_utc AND continuation IS NOT NULL AND continuation IN ('more', 'exhausted') AND (candidate_count > 0 OR (page_kind = 'verb_core' AND duplicate_count > 0) OR continuation = 'exhausted')) OR (state <> 'committed' AND committed_at_utc IS NULL AND continuation IS NULL))");
            table.HasCheckConstraint("CK_dqp_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
        });
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever().IsRequired();
        builder.Property(item => item.OperationId).HasColumnName("operation_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.PageKind).HasColumnName("page_kind").HasColumnType("text").IsRequired();
        builder.Property(item => item.PageNumber).HasColumnName("page_number").HasColumnType("integer").IsRequired();
        builder.Property(item => item.PageReference).HasColumnName("page_reference").HasColumnType("text").IsRequired();
        builder.Property(item => item.State).HasColumnName("state").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.PageState).IsRequired();
        builder.Property(item => item.Continuation).HasColumnName("continuation").HasColumnType("text");
        builder.Property(item => item.CandidateCount).HasColumnName("candidate_count").HasColumnType("integer").IsRequired();
        builder.Property(item => item.DuplicateCount).HasColumnName("duplicate_count").HasColumnType("integer").IsRequired();
        builder.Property(item => item.ProviderSourceId).HasColumnName("provider_source_id").HasColumnType("uuid");
        builder.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.CommittedAtUtc).HasColumnName("committed_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.LastFailureCode).HasColumnName("last_failure_code").HasColumnType("text");

        builder.HasIndex(item => new { item.OperationId, item.PageNumber }).IsUnique().HasDatabaseName("UX_dqp_sequence");
        builder.HasAlternateKey(item => new { item.OperationId, item.Id }).HasName("UX_dqp_scope");

        builder.HasOne<DictionaryQueryOperation>().WithMany().HasForeignKey(item => item.OperationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_pages_1");
        builder.HasOne<DictionarySource>().WithMany().HasForeignKey(item => item.ProviderSourceId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_dq_pages_2");
    }
}
