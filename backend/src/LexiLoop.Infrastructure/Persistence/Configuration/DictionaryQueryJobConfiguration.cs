using LexiLoop.Domain.Models.Dictionary;
using LexiLoop.Domain.Models.Languages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LexiLoop.Infrastructure.Persistence.Configuration;

public sealed class DictionaryQueryJobConfiguration : IEntityTypeConfiguration<DictionaryQueryJob>
{
    public void Configure(EntityTypeBuilder<DictionaryQueryJob> builder)
    {
        builder.ToTable("dictionary_query_jobs", table =>
        {
            table.HasCheckConstraint("CK_dqj_purpose", "purpose IN ('discovery', 'core', 'assessment', 'optional')");
            table.HasCheckConstraint("CK_dqj_shape", "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND ((word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')) OR (stage = 'lexical_relations' AND schema_version IN ('lexiloop-ai-sense-details-v1', 'lexiloop-ai-sense-details-v2', 'lexiloop-ai-sense-details-v3') AND word_sense_id IS NOT NULL AND request_key = 'details') OR (stage = 'grammar_morphology' AND schema_version = 'lexiloop-ai-verb-grammar-section-v1' AND ((word_sense_id IS NULL AND (request_key IN ('classification', 'principal_parts') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$')) OR (word_sense_id IS NOT NULL AND request_key = 'sense_valency'))))))");
            table.HasCheckConstraint("CK_dqj_state", "state IN ('pending', 'in_progress', 'waiting_external', 'completed', 'failed', 'cancelled') AND (state <> 'in_progress' OR (work_item_id IS NOT NULL AND context_json IS NOT NULL AND started_at_utc IS NOT NULL AND deadline_at_utc IS NOT NULL))");
            table.HasCheckConstraint("CK_dqj_schema", "(char_length(schema_version) BETWEEN 1 AND 64 AND octet_length(schema_version) = char_length(schema_version))");
            table.HasCheckConstraint("CK_dqj_request_key", "(char_length(request_key) BETWEEN 1 AND 128 AND octet_length(request_key) = char_length(request_key) AND (request_key IN ('owner', 'details', 'classification', 'principal_parts', 'sense_valency') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$'))");
            table.HasCheckConstraint("CK_dqj_context", "(context_json IS NULL OR (jsonb_typeof(context_json) = 'object' AND octet_length(context_json::text) <= 262144))");
            table.HasCheckConstraint("CK_dqj_times", "not_before_utc >= created_at_utc AND ((started_at_utc IS NULL AND deadline_at_utc IS NULL) OR (started_at_utc IS NOT NULL AND deadline_at_utc IS NOT NULL AND created_at_utc <= started_at_utc AND started_at_utc < deadline_at_utc)) AND (completed_at_utc IS NULL OR (completed_at_utc >= created_at_utc AND (started_at_utc IS NULL OR completed_at_utc >= started_at_utc)))");
            table.HasCheckConstraint("CK_dqj_terminal", "((state IN ('completed', 'failed', 'cancelled') AND completed_at_utc IS NOT NULL) OR (state IN ('pending', 'in_progress', 'waiting_external') AND completed_at_utc IS NULL)) AND (state <> 'waiting_external' OR work_item_id IS NULL)");
            table.HasCheckConstraint("CK_dqj_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
        });
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Id).HasColumnName("id").HasColumnType("uuid").ValueGeneratedNever().IsRequired();
        builder.Property(item => item.OperationId).HasColumnName("operation_id").HasColumnType("uuid").IsRequired();
        builder.Property(item => item.PageId).HasColumnName("page_id").HasColumnType("uuid");
        builder.Property(item => item.CandidateId).HasColumnName("candidate_id").HasColumnType("uuid");
        builder.Property(item => item.WordLexemeId).HasColumnName("word_lexeme_id").HasColumnType("uuid");
        builder.Property(item => item.WordSenseId).HasColumnName("word_sense_id").HasColumnType("uuid");
        builder.Property(item => item.RequestKey).HasColumnName("request_key").HasColumnType("text").IsRequired();
        builder.Property(item => item.Purpose).HasColumnName("purpose").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.JobPurpose).IsRequired();
        builder.Property(item => item.Stage).HasColumnName("stage").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.DictionaryAiStage).IsRequired();
        builder.Property(item => item.SchemaVersion).HasColumnName("schema_version").HasColumnType("text").IsRequired();
        builder.Property(item => item.State).HasColumnName("state").HasColumnType("text").HasConversion(DictionaryQueryEnumConversions.JobState).IsRequired();
        builder.Property(item => item.WorkItemId).HasColumnName("work_item_id").HasColumnType("uuid");
        builder.Property(item => item.ContextJson).HasColumnName("context_json").HasColumnType("jsonb");
        builder.Property(item => item.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.NotBeforeUtc).HasColumnName("not_before_utc").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(item => item.StartedAtUtc).HasColumnName("started_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.DeadlineAtUtc).HasColumnName("deadline_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.CompletedAtUtc).HasColumnName("completed_at_utc").HasColumnType("timestamp with time zone");
        builder.Property(item => item.LastFailureCode).HasColumnName("last_failure_code").HasColumnType("text");

        builder.HasAlternateKey(item => new { item.OperationId, item.Id }).HasName("UX_dqj_scope");
        builder.HasIndex(item => new { item.OperationId, item.PageId }).IsUnique().HasFilter("purpose='discovery'").HasDatabaseName("UX_dqj_page");
        builder.HasIndex(item => new { item.OperationId, item.CandidateId, item.Stage }).IsUnique().HasFilter("purpose='core'").HasDatabaseName("UX_dqj_core");
        builder.HasIndex(item => new { item.OperationId, item.WordLexemeId, item.Purpose, item.Stage, item.WordSenseId, item.RequestKey }).IsUnique().AreNullsDistinct(false).HasAnnotation("LexiLoop:IndexExpression", "COALESCE(word_sense_id, '00000000-0000-0000-0000-000000000000'::uuid)").HasFilter("purpose IN ('assessment','optional')").HasDatabaseName("UX_dqj_owner_stage");
        builder.HasIndex(item => item.WorkItemId).IsUnique().HasFilter("work_item_id IS NOT NULL").HasDatabaseName("UX_dqj_work");
        builder.HasIndex(item => new { item.State, item.NotBeforeUtc, item.CreatedAtUtc, item.Id }).HasDatabaseName("IX_dqj_queue");

        builder.HasOne<DictionaryQueryOperation>().WithMany().HasForeignKey(item => item.OperationId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_jobs_1");
        builder.HasOne<DictionaryQueryPage>().WithMany().HasForeignKey(item => new { item.OperationId, item.PageId }).HasPrincipalKey(parent => new { parent.OperationId, parent.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_jobs_2");
        builder.HasOne<DictionaryQueryCandidate>().WithMany().HasForeignKey(item => new { item.OperationId, item.CandidateId }).HasPrincipalKey(parent => new { parent.OperationId, parent.Id })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_jobs_3");
        builder.HasOne<WordLexeme>().WithMany().HasForeignKey(item => item.WordLexemeId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_dq_jobs_4");
        builder.HasOne<WordSense>().WithMany().HasForeignKey(item => new { item.WordLexemeId, item.WordSenseId })
            .HasPrincipalKey(parent => new { parent.WordLexemeId, parent.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_dq_jobs_sense_owner");
        builder.HasOne<DictionaryAiWorkItem>().WithMany().HasForeignKey(item => item.WorkItemId)
            .OnDelete(DeleteBehavior.SetNull).HasConstraintName("FK_dq_jobs_5");
    }
}
