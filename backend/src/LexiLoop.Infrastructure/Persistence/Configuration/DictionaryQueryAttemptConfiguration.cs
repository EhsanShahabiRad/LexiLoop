using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryQueryAttemptConfiguration : IEntityTypeConfiguration<DictionaryQueryAttempt>
{
    public void Configure(EntityTypeBuilder<DictionaryQueryAttempt> builder)
    {
        builder.ToTable("dictionary_query_attempts", table =>
        {
            table.HasCheckConstraint("CK_dqa_kind", "request_kind IN ('input_count', 'generation')");
            table.HasCheckConstraint("CK_dqa_state", "state IN ('prepared', 'dispatching', 'settled', 'cancelled', 'unknown')");
            table.HasCheckConstraint("CK_dqa_shape", "((request_kind = 'input_count' AND attempt_number BETWEEN 1 AND 2 AND count_attempt_id IS NULL AND reserved_input_tokens = 0 AND reserved_output_tokens = 0 AND reserved_usd = 0) OR (request_kind = 'generation' AND attempt_number BETWEEN 1 AND 2 AND count_attempt_id IS NOT NULL AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND reserved_input_tokens = counted_input_tokens AND reserved_output_tokens BETWEEN 1 AND 16384))");
            table.HasCheckConstraint("CK_dqa_nonnegative", "reserved_usd >= 0 AND (actual_input_tokens IS NULL OR actual_input_tokens > 0) AND (actual_output_tokens IS NULL OR actual_output_tokens >= 0) AND (actual_reasoning_tokens IS NULL OR actual_reasoning_tokens >= 0) AND (actual_usd IS NULL OR actual_usd >= 0)");
            table.HasCheckConstraint("CK_dqa_usage", "(state <> 'settled' OR ((request_kind = 'generation' AND actual_input_tokens IS NOT NULL AND actual_output_tokens IS NOT NULL AND actual_reasoning_tokens IS NOT NULL AND actual_usd IS NOT NULL AND actual_input_tokens <= reserved_input_tokens AND actual_output_tokens <= reserved_output_tokens AND actual_reasoning_tokens <= actual_output_tokens AND actual_usd <= reserved_usd) OR (request_kind = 'input_count' AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NOT NULL AND actual_usd = 0)))");
            table.HasCheckConstraint("CK_dqa_outcome", "((state = 'prepared' AND dispatched_at_utc IS NULL AND settled_at_utc IS NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state IN ('dispatching', 'unknown') AND dispatched_at_utc IS NOT NULL AND settled_at_utc IS NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state = 'cancelled' AND dispatched_at_utc IS NULL AND settled_at_utc IS NOT NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state = 'settled' AND dispatched_at_utc IS NOT NULL AND settled_at_utc IS NOT NULL))");
            table.HasCheckConstraint("CK_dqa_times", "(dispatched_at_utc IS NULL OR dispatched_at_utc >= created_at_utc) AND (settled_at_utc IS NULL OR (settled_at_utc >= created_at_utc AND (dispatched_at_utc IS NULL OR settled_at_utc >= dispatched_at_utc)))");
            table.HasCheckConstraint("CK_dqa_metadata", "(char_length(model_code) BETWEEN 1 AND 128 AND octet_length(model_code) = char_length(model_code)) AND (char_length(rate_policy_version) BETWEEN 1 AND 64 AND octet_length(rate_policy_version) = char_length(rate_policy_version))");
            table.HasCheckConstraint("CK_dqa_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
        });
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever().IsRequired();
        builder.Property(item => item.OperationId).HasColumnName("operation_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.JobId).HasColumnName("job_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.RequestKind).HasColumnName("request_kind").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.RequestKind).IsRequired();
        builder.Property(item => item.AttemptNumber).HasColumnName("attempt_number").HasColumnType("integer").IsRequired();
        builder.Property(item => item.State).HasColumnName("state").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.AttemptState).IsRequired();
        builder.Property(item => item.CountAttemptId).HasColumnName("count_attempt_id").HasColumnType("uuid");
        builder.Property(item => item.CountedInputTokens).HasColumnName("counted_input_tokens").HasColumnType("integer");
        builder.Property(item => item.ReservedInputTokens).HasColumnName("reserved_input_tokens").HasColumnType("integer").IsRequired();
        builder.Property(item => item.ReservedOutputTokens).HasColumnName("reserved_output_tokens").HasColumnType("integer").IsRequired();
        builder.Property(item => item.ReservedUsd).HasColumnName("reserved_usd").HasColumnType("numeric(18,8)").IsRequired();
        builder.Property(item => item.ActualInputTokens).HasColumnName("actual_input_tokens").HasColumnType("integer");
        builder.Property(item => item.ActualOutputTokens).HasColumnName("actual_output_tokens").HasColumnType("integer");
        builder.Property(item => item.ActualReasoningTokens).HasColumnName("actual_reasoning_tokens").HasColumnType("integer");
        builder.Property(item => item.ActualUsd).HasColumnName("actual_usd").HasColumnType("numeric(18,8)");
        builder.Property(item => item.ModelCode).HasColumnName("model_code").HasColumnType("text").IsRequired();
        builder.Property(item => item.RatePolicyVersion).HasColumnName("rate_policy_version").HasColumnType("text").IsRequired();
        builder.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.DispatchedAtUtc).HasColumnName("dispatched_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.SettledAtUtc).HasColumnName("settled_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.LastFailureCode).HasColumnName("last_failure_code").HasColumnType("text");

        builder.HasIndex(item => new { item.JobId, item.RequestKind, item.AttemptNumber }).IsUnique().HasDatabaseName("UX_dqa_sequence");
        builder.HasIndex(item => new { item.OperationId, item.State, item.JobId }).HasDatabaseName("IX_dqa_budget");
        builder.HasIndex(item => new { item.State, item.DispatchedAtUtc }).HasDatabaseName("IX_dqa_recovery");

        builder.HasOne<DictionaryQueryJob>().WithMany().HasForeignKey(item => new { item.OperationId, item.JobId }).HasPrincipalKey(parent => new { parent.OperationId, parent.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_attempts_1");
        builder.HasOne<DictionaryQueryAttempt>().WithMany().HasForeignKey(item => item.CountAttemptId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_attempts_2");
    }
}
