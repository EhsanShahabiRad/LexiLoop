using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryQueryOperationConfiguration : IEntityTypeConfiguration<DictionaryQueryOperation>
{
    public void Configure(EntityTypeBuilder<DictionaryQueryOperation> builder)
    {
        builder.ToTable("dictionary_query_operations", table =>
        {
            table.HasCheckConstraint("CK_dqo_identity", "char_length(normalized_query_text) BETWEEN 1 AND 256 AND octet_length(normalized_query_text) <= 1024");
            table.HasCheckConstraint("CK_dqo_languages", "learning_language_id <> reference_language_id AND query_language_id IN (learning_language_id, reference_language_id)");
            table.HasCheckConstraint("CK_dqo_versions", "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5')");
            table.HasCheckConstraint("CK_dqo_states", "execution_state IN ('queued', 'running', 'closed', 'suspended') AND discovery_state IN ('not_requested', 'pending', 'running', 'exhausted', 'uncertain', 'limited', 'failed', 'blocked')");
            table.HasCheckConstraint("CK_dqo_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
            table.HasCheckConstraint("CK_dqo_bounds", "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version IN ('lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5') AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
            table.HasCheckConstraint("CK_dqo_context", "jsonb_typeof(context_json) = 'object' AND octet_length(context_json::text) <= 131072");
            table.HasCheckConstraint("CK_dqo_times", "requested_at_utc <= created_at_utc AND created_at_utc <= updated_at_utc AND expires_at_utc = requested_at_utc + CASE WHEN limits_version IN ('lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5') THEN interval '4800 seconds' ELSE interval '900 seconds' END AND (first_usable_at_utc IS NULL OR (first_usable_at_utc >= created_at_utc AND first_usable_at_utc <= expires_at_utc)) AND (discovery_completed_at_utc IS NULL OR (discovery_completed_at_utc >= created_at_utc AND discovery_completed_at_utc <= expires_at_utc)) AND (core_completed_at_utc IS NULL OR (core_completed_at_utc >= created_at_utc AND core_completed_at_utc <= expires_at_utc)) AND (closed_at_utc IS NULL OR (closed_at_utc >= created_at_utc AND closed_at_utc <= updated_at_utc))");
            table.HasCheckConstraint("CK_dqo_optional", "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + CASE WHEN limits_version IN ('lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5') THEN interval '2400 seconds' WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r3' THEN interval '600 seconds' ELSE interval '180 seconds' END, expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");
            table.HasCheckConstraint("CK_dqo_review", "(next_discovery_review_at_utc IS NULL OR (discovery_state = 'exhausted' AND discovery_completed_at_utc IS NOT NULL AND core_completed_at_utc IS NOT NULL AND first_usable_at_utc IS NOT NULL AND next_discovery_review_at_utc > discovery_completed_at_utc AND next_discovery_review_at_utc > core_completed_at_utc AND next_discovery_review_at_utc > first_usable_at_utc))");
            table.HasCheckConstraint("CK_dqo_terminal", "((execution_state IN ('closed', 'suspended') AND closed_at_utc IS NOT NULL) OR (execution_state IN ('queued', 'running') AND closed_at_utc IS NULL))");
        });
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever().IsRequired();
        builder.Property(item => item.NormalizedQueryText).HasColumnName("normalized_query_text").HasColumnType("text").IsRequired();
        builder.Property(item => item.QueryLanguageId).HasColumnName("query_language_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.LearningLanguageId).HasColumnName("learning_language_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.ReferenceLanguageId).HasColumnName("reference_language_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.ProfileVersion).HasColumnName("profile_version").HasColumnType("text").IsRequired();
        builder.Property(item => item.ContractVersion).HasColumnName("contract_version").HasColumnType("text").IsRequired();
        builder.Property(item => item.LimitsVersion).HasColumnName("limits_version").HasColumnType("text").IsRequired();
        builder.Property(item => item.AllocationId).HasColumnName("allocation_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.ExecutionState).HasColumnName("execution_state").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.ExecutionState).IsRequired();
        builder.Property(item => item.DiscoveryState).HasColumnName("discovery_state").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.DiscoveryState).IsRequired();
        builder.Property(item => item.LastFailureCode).HasColumnName("last_failure_code").HasColumnType("text");
        builder.Property(item => item.NextPageNumber).HasColumnName("next_page_number").HasColumnType("integer").IsRequired();
        builder.Property(item => item.ResultRevision).HasColumnName("result_revision").HasColumnType("bigint").IsRequired();
        builder.Property(item => item.LastResultOrdinal).HasColumnName("last_result_ordinal").HasColumnType("integer").IsRequired();
        builder.Property(item => item.ContextJson).HasColumnName("context_json").HasColumnType("jsonb").IsRequired();
        builder.Property(item => item.RequestedAtUtc).HasColumnName("requested_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.ExpiresAtUtc).HasColumnName("expires_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.FirstUsableAtUtc).HasColumnName("first_usable_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.DiscoveryCompletedAtUtc).HasColumnName("discovery_completed_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.CoreCompletedAtUtc).HasColumnName("core_completed_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.NextDiscoveryReviewAtUtc).HasColumnName("next_discovery_review_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.OptionalRequestedAtUtc).HasColumnName("optional_requested_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.OptionalDeadlineAtUtc).HasColumnName("optional_deadline_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.OptionalCompletedAtUtc).HasColumnName("optional_completed_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.ClosedAtUtc).HasColumnName("closed_at_utc").HasColumnType("timestamp with time zone");

        builder.HasIndex(item => new { item.NormalizedQueryText, item.QueryLanguageId, item.LearningLanguageId, item.ReferenceLanguageId, item.ProfileVersion, item.ContractVersion, item.LimitsVersion }).IsUnique().HasFilter("execution_state IN ('queued','running','suspended')").HasDatabaseName("UX_dqo_active_query");
        builder.HasIndex(item => new { item.NormalizedQueryText, item.QueryLanguageId, item.LearningLanguageId, item.ReferenceLanguageId, item.ProfileVersion, item.ContractVersion, item.CreatedAtUtc }).HasDatabaseName("IX_dqo_reuse");
        builder.HasIndex(item => new { item.ExecutionState, item.CreatedAtUtc, item.Id }).HasDatabaseName("IX_dqo_scheduler");
        builder.HasIndex(item => new { item.AllocationId, item.ExecutionState }).HasDatabaseName("IX_dqo_allocation");

        builder.HasOne<Language>().WithMany().HasForeignKey(item => item.QueryLanguageId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_operations_1");
        builder.HasOne<Language>().WithMany().HasForeignKey(item => item.LearningLanguageId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_operations_2");
        builder.HasOne<Language>().WithMany().HasForeignKey(item => item.ReferenceLanguageId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_operations_3");
    }
}
