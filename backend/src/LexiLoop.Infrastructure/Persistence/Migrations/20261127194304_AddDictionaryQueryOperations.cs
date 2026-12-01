using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDictionaryQueryOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dictionary_query_operations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    normalized_query_text = table.Column<string>(type: "text", nullable: false),
                    query_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    learning_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_version = table.Column<string>(type: "text", nullable: false),
                    contract_version = table.Column<string>(type: "text", nullable: false),
                    limits_version = table.Column<string>(type: "text", nullable: false),
                    allocation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    execution_state = table.Column<string>(type: "text", nullable: false),
                    discovery_state = table.Column<string>(type: "text", nullable: false),
                    last_failure_code = table.Column<string>(type: "text", nullable: true),
                    next_page_number = table.Column<int>(type: "integer", nullable: false),
                    result_revision = table.Column<long>(type: "bigint", nullable: false),
                    last_result_ordinal = table.Column<int>(type: "integer", nullable: false),
                    context_json = table.Column<string>(type: "jsonb", nullable: false),
                    requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    first_usable_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    discovery_completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    core_completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    next_discovery_review_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    optional_requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    optional_deadline_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    optional_completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    closed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_query_operations", x => x.id);
                    table.CheckConstraint("CK_dqo_bounds", "next_page_number BETWEEN 1 AND 5 AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
                    table.CheckConstraint("CK_dqo_context", "jsonb_typeof(context_json) = 'object' AND octet_length(context_json::text) <= 131072");
                    table.CheckConstraint("CK_dqo_identity", "char_length(normalized_query_text) BETWEEN 1 AND 256 AND octet_length(normalized_query_text) <= 1024");
                    table.CheckConstraint("CK_dqo_languages", "learning_language_id <> reference_language_id AND query_language_id IN (learning_language_id, reference_language_id)");
                    table.CheckConstraint("CK_dqo_optional", "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + interval '180 seconds', expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");
                    table.CheckConstraint("CK_dqo_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
                    table.CheckConstraint("CK_dqo_review", "(next_discovery_review_at_utc IS NULL OR (discovery_state = 'exhausted' AND discovery_completed_at_utc IS NOT NULL AND core_completed_at_utc IS NOT NULL AND first_usable_at_utc IS NOT NULL AND next_discovery_review_at_utc > discovery_completed_at_utc AND next_discovery_review_at_utc > core_completed_at_utc AND next_discovery_review_at_utc > first_usable_at_utc))");
                    table.CheckConstraint("CK_dqo_states", "execution_state IN ('queued', 'running', 'closed', 'suspended') AND discovery_state IN ('not_requested', 'pending', 'running', 'exhausted', 'uncertain', 'limited', 'failed', 'blocked')");
                    table.CheckConstraint("CK_dqo_terminal", "((execution_state IN ('closed', 'suspended') AND closed_at_utc IS NOT NULL) OR (execution_state IN ('queued', 'running') AND closed_at_utc IS NULL))");
                    table.CheckConstraint("CK_dqo_times", "requested_at_utc <= created_at_utc AND created_at_utc <= updated_at_utc AND expires_at_utc = requested_at_utc + interval '900 seconds' AND (first_usable_at_utc IS NULL OR (first_usable_at_utc >= created_at_utc AND first_usable_at_utc <= expires_at_utc)) AND (discovery_completed_at_utc IS NULL OR (discovery_completed_at_utc >= created_at_utc AND discovery_completed_at_utc <= expires_at_utc)) AND (core_completed_at_utc IS NULL OR (core_completed_at_utc >= created_at_utc AND core_completed_at_utc <= expires_at_utc)) AND (closed_at_utc IS NULL OR (closed_at_utc >= created_at_utc AND closed_at_utc <= updated_at_utc))");
                    table.CheckConstraint("CK_dqo_versions", "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version = 'lexiloop-ai-query-operation-limits-v3'");
                    table.ForeignKey(
                        name: "FK_dq_operations_1",
                        column: x => x.query_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_operations_2",
                        column: x => x.learning_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_operations_3",
                        column: x => x.reference_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_query_pages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_number = table.Column<int>(type: "integer", nullable: false),
                    page_reference = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    continuation = table.Column<string>(type: "text", nullable: true),
                    candidate_count = table.Column<int>(type: "integer", nullable: false),
                    duplicate_count = table.Column<int>(type: "integer", nullable: false),
                    provider_source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    committed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_failure_code = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_query_pages", x => x.id);
                    table.UniqueConstraint("UX_dqp_scope", x => new { x.operation_id, x.id });
                    table.CheckConstraint("CK_dqp_commit", "((state = 'committed' AND committed_at_utc IS NOT NULL AND committed_at_utc >= created_at_utc AND continuation IS NOT NULL AND continuation IN ('more', 'exhausted') AND (candidate_count > 0 OR continuation = 'exhausted')) OR (state <> 'committed' AND committed_at_utc IS NULL AND continuation IS NULL))");
                    table.CheckConstraint("CK_dqp_count", "candidate_count >= 0 AND duplicate_count >= 0 AND candidate_count + duplicate_count <= 4 AND (state <> 'committed' OR ((continuation = 'more' AND candidate_count = 4 AND duplicate_count = 0) OR (continuation = 'exhausted' AND (candidate_count > 0 OR duplicate_count = 0))))");
                    table.CheckConstraint("CK_dqp_page", "page_number BETWEEN 1 AND 4 AND page_reference = 'page_' || page_number::text");
                    table.CheckConstraint("CK_dqp_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
                    table.CheckConstraint("CK_dqp_state", "state IN ('pending', 'running', 'committed', 'failed')");
                    table.ForeignKey(
                        name: "FK_dq_pages_1",
                        column: x => x.operation_id,
                        principalTable: "dictionary_query_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_pages_2",
                        column: x => x.provider_source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_query_results",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    visible_revision = table.Column<long>(type: "bigint", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_query_results", x => x.id);
                    table.CheckConstraint("CK_dqr_bounds", "ordinal BETWEEN 1 AND 4096 AND visible_revision > 0");
                    table.ForeignKey(
                        name: "FK_dq_results_1",
                        column: x => x.operation_id,
                        principalTable: "dictionary_query_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_results_2",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_query_candidates",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    page_candidate_reference = table.Column<string>(type: "text", nullable: false),
                    lemma = table.Column<string>(type: "text", nullable: false),
                    part_of_speech_code = table.Column<string>(type: "text", nullable: false),
                    entry_kind = table.Column<string>(type: "text", nullable: false),
                    identity_profile = table.Column<string>(type: "text", nullable: true),
                    variant_code = table.Column<string>(type: "text", nullable: true),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: true),
                    state = table.Column<string>(type: "text", nullable: false),
                    last_failure_code = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_query_candidates", x => x.id);
                    table.UniqueConstraint("UX_dqc_scope", x => new { x.operation_id, x.id });
                    table.CheckConstraint("CK_dqc_identity", "((part_of_speech_code = 'verb' AND identity_profile IS NOT NULL AND identity_profile = 'de-verb-lexical-identity-v1' AND variant_code IS NOT NULL AND variant_code IN ('simple', 'separable_prefix_stress', 'inseparable_stem_stress')) OR (part_of_speech_code <> 'verb' AND identity_profile IS NULL AND variant_code IS NULL))");
                    table.CheckConstraint("CK_dqc_kind", "entry_kind IN ('word', 'phrase', 'expression', 'abbreviation', 'symbol')");
                    table.CheckConstraint("CK_dqc_ordinal", "ordinal BETWEEN 1 AND 16");
                    table.CheckConstraint("CK_dqc_pos", "part_of_speech_code IN ('adjective', 'adverb', 'interjection', 'numeral', 'pronoun', 'noun', 'verb', 'adposition', 'function_word', 'phrase')");
                    table.CheckConstraint("CK_dqc_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
                    table.CheckConstraint("CK_dqc_state", "state IN ('pending', 'working', 'usable', 'unsupported', 'blocked', 'failed') AND (part_of_speech_code = 'verb' OR state = 'unsupported') AND (state <> 'usable' OR word_lexeme_id IS NOT NULL)");
                    table.CheckConstraint("CK_dqc_text", "char_length(lemma) BETWEEN 1 AND 256 AND octet_length(lemma) <= 1024 AND page_candidate_reference ~ '^[A-Za-z][A-Za-z0-9_]{0,63}$'");
                    table.CheckConstraint("CK_dqc_times", "updated_at_utc >= created_at_utc");
                    table.ForeignKey(
                        name: "FK_dq_candidates_1",
                        column: x => x.operation_id,
                        principalTable: "dictionary_query_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_candidates_2",
                        columns: x => new { x.operation_id, x.page_id },
                        principalTable: "dictionary_query_pages",
                        principalColumns: new[] { "operation_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_candidates_3",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_query_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    candidate_id = table.Column<Guid>(type: "uuid", nullable: true),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: true),
                    purpose = table.Column<string>(type: "text", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: false),
                    schema_version = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    work_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    context_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    not_before_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    started_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deadline_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_failure_code = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_query_jobs", x => x.id);
                    table.UniqueConstraint("UX_dqj_scope", x => new { x.operation_id, x.id });
                    table.CheckConstraint("CK_dqj_context", "(context_json IS NULL OR (jsonb_typeof(context_json) = 'object' AND octet_length(context_json::text) <= 262144))");
                    table.CheckConstraint("CK_dqj_purpose", "purpose IN ('discovery', 'core', 'assessment', 'optional')");
                    table.CheckConstraint("CK_dqj_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
                    table.CheckConstraint("CK_dqj_schema", "(char_length(schema_version) BETWEEN 1 AND 64 AND octet_length(schema_version) = char_length(schema_version))");
                    table.CheckConstraint("CK_dqj_shape", "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')))");
                    table.CheckConstraint("CK_dqj_state", "state IN ('pending', 'in_progress', 'waiting_external', 'completed', 'failed', 'cancelled') AND (state <> 'in_progress' OR (work_item_id IS NOT NULL AND context_json IS NOT NULL AND started_at_utc IS NOT NULL AND deadline_at_utc IS NOT NULL))");
                    table.CheckConstraint("CK_dqj_terminal", "((state IN ('completed', 'failed', 'cancelled') AND completed_at_utc IS NOT NULL) OR (state IN ('pending', 'in_progress', 'waiting_external') AND completed_at_utc IS NULL)) AND (state <> 'waiting_external' OR work_item_id IS NULL)");
                    table.CheckConstraint("CK_dqj_times", "not_before_utc >= created_at_utc AND ((started_at_utc IS NULL AND deadline_at_utc IS NULL) OR (started_at_utc IS NOT NULL AND deadline_at_utc IS NOT NULL AND created_at_utc <= started_at_utc AND started_at_utc < deadline_at_utc)) AND (completed_at_utc IS NULL OR (completed_at_utc >= created_at_utc AND (started_at_utc IS NULL OR completed_at_utc >= started_at_utc)))");
                    table.ForeignKey(
                        name: "FK_dq_jobs_1",
                        column: x => x.operation_id,
                        principalTable: "dictionary_query_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_jobs_2",
                        columns: x => new { x.operation_id, x.page_id },
                        principalTable: "dictionary_query_pages",
                        principalColumns: new[] { "operation_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_jobs_3",
                        columns: x => new { x.operation_id, x.candidate_id },
                        principalTable: "dictionary_query_candidates",
                        principalColumns: new[] { "operation_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_jobs_4",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_jobs_5",
                        column: x => x.work_item_id,
                        principalTable: "dictionary_ai_work_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_query_attempts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_kind = table.Column<string>(type: "text", nullable: false),
                    attempt_number = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    count_attempt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    counted_input_tokens = table.Column<int>(type: "integer", nullable: true),
                    reserved_input_tokens = table.Column<int>(type: "integer", nullable: false),
                    reserved_output_tokens = table.Column<int>(type: "integer", nullable: false),
                    reserved_usd = table.Column<decimal>(type: "numeric(18,8)", nullable: false),
                    actual_input_tokens = table.Column<int>(type: "integer", nullable: true),
                    actual_output_tokens = table.Column<int>(type: "integer", nullable: true),
                    actual_reasoning_tokens = table.Column<int>(type: "integer", nullable: true),
                    actual_usd = table.Column<decimal>(type: "numeric(18,8)", nullable: true),
                    model_code = table.Column<string>(type: "text", nullable: false),
                    rate_policy_version = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    dispatched_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    settled_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_failure_code = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_query_attempts", x => x.id);
                    table.CheckConstraint("CK_dqa_kind", "request_kind IN ('input_count', 'generation')");
                    table.CheckConstraint("CK_dqa_metadata", "(char_length(model_code) BETWEEN 1 AND 128 AND octet_length(model_code) = char_length(model_code)) AND (char_length(rate_policy_version) BETWEEN 1 AND 64 AND octet_length(rate_policy_version) = char_length(rate_policy_version))");
                    table.CheckConstraint("CK_dqa_nonnegative", "reserved_usd >= 0 AND (actual_input_tokens IS NULL OR actual_input_tokens > 0) AND (actual_output_tokens IS NULL OR actual_output_tokens >= 0) AND (actual_reasoning_tokens IS NULL OR actual_reasoning_tokens >= 0) AND (actual_usd IS NULL OR actual_usd >= 0)");
                    table.CheckConstraint("CK_dqa_outcome", "((state = 'prepared' AND dispatched_at_utc IS NULL AND settled_at_utc IS NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state IN ('dispatching', 'unknown') AND dispatched_at_utc IS NOT NULL AND settled_at_utc IS NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state = 'cancelled' AND dispatched_at_utc IS NULL AND settled_at_utc IS NOT NULL AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NULL) OR (state = 'settled' AND dispatched_at_utc IS NOT NULL AND settled_at_utc IS NOT NULL))");
                    table.CheckConstraint("CK_dqa_reason", "(last_failure_code IS NULL OR last_failure_code IN ('invalid_input', 'unsupported_profile', 'unsupported_identity', 'ambiguous_canonical_identity', 'invalid_candidate', 'invalid_references', 'invalid_provider_json', 'provider_refusal', 'provider_unavailable', 'provider_suspended', 'persistence_unavailable', 'context_limit', 'context_changed', 'not_query_bound', 'work_not_owned', 'lease_expired', 'candidate_limit', 'page_limit', 'queue_capacity', 'retention_capacity', 'rate_limit', 'deadline_exceeded', 'cancelled', 'no_supported_result', 'correction_required', 'pending_review', 'chain_budget_limit', 'job_cost_limit', 'run_cost_limit', 'usage_mismatch', 'unknown_billing', 'non_advancing_page', 'cursor_invalid', 'allocation_inactive'))");
                    table.CheckConstraint("CK_dqa_shape", "((request_kind = 'input_count' AND attempt_number = 1 AND count_attempt_id IS NULL AND reserved_input_tokens = 0 AND reserved_output_tokens = 0 AND reserved_usd = 0) OR (request_kind = 'generation' AND attempt_number BETWEEN 1 AND 2 AND count_attempt_id IS NOT NULL AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND reserved_input_tokens = counted_input_tokens AND reserved_output_tokens BETWEEN 1 AND 16384))");
                    table.CheckConstraint("CK_dqa_state", "state IN ('prepared', 'dispatching', 'settled', 'cancelled', 'unknown')");
                    table.CheckConstraint("CK_dqa_times", "(dispatched_at_utc IS NULL OR dispatched_at_utc >= created_at_utc) AND (settled_at_utc IS NULL OR (settled_at_utc >= created_at_utc AND (dispatched_at_utc IS NULL OR settled_at_utc >= dispatched_at_utc)))");
                    table.CheckConstraint("CK_dqa_usage", "(state <> 'settled' OR ((request_kind = 'generation' AND actual_input_tokens IS NOT NULL AND actual_output_tokens IS NOT NULL AND actual_reasoning_tokens IS NOT NULL AND actual_usd IS NOT NULL AND actual_input_tokens <= reserved_input_tokens AND actual_output_tokens <= reserved_output_tokens AND actual_reasoning_tokens <= actual_output_tokens AND actual_usd <= reserved_usd) OR (request_kind = 'input_count' AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND actual_input_tokens IS NULL AND actual_output_tokens IS NULL AND actual_reasoning_tokens IS NULL AND actual_usd IS NOT NULL AND actual_usd = 0)))");
                    table.ForeignKey(
                        name: "FK_dq_attempts_1",
                        columns: x => new { x.operation_id, x.job_id },
                        principalTable: "dictionary_query_jobs",
                        principalColumns: new[] { "operation_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dq_attempts_2",
                        column: x => x.count_attempt_id,
                        principalTable: "dictionary_query_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dqa_budget",
                table: "dictionary_query_attempts",
                columns: new[] { "operation_id", "state", "job_id" });

            migrationBuilder.CreateIndex(
                name: "IX_dqa_recovery",
                table: "dictionary_query_attempts",
                columns: new[] { "state", "dispatched_at_utc" });

            migrationBuilder.CreateIndex(
                name: "UX_dqa_sequence",
                table: "dictionary_query_attempts",
                columns: new[] { "job_id", "request_kind", "attempt_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dqc_pending",
                table: "dictionary_query_candidates",
                columns: new[] { "state", "operation_id", "ordinal" });

            migrationBuilder.CreateIndex(
                name: "UX_dqc_ordinal",
                table: "dictionary_query_candidates",
                columns: new[] { "operation_id", "ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_dqc_other_identity",
                table: "dictionary_query_candidates",
                columns: new[] { "operation_id", "lemma", "part_of_speech_code", "entry_kind" },
                unique: true,
                filter: "part_of_speech_code<>'verb'");

            migrationBuilder.CreateIndex(
                name: "UX_dqc_owner",
                table: "dictionary_query_candidates",
                columns: new[] { "operation_id", "word_lexeme_id" },
                unique: true,
                filter: "word_lexeme_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_dqc_page_ref",
                table: "dictionary_query_candidates",
                columns: new[] { "page_id", "page_candidate_reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_dqc_verb_identity",
                table: "dictionary_query_candidates",
                columns: new[] { "operation_id", "lemma", "part_of_speech_code", "entry_kind", "identity_profile", "variant_code" },
                unique: true,
                filter: "part_of_speech_code='verb'");

            migrationBuilder.CreateIndex(
                name: "IX_dqj_queue",
                table: "dictionary_query_jobs",
                columns: new[] { "state", "not_before_utc", "created_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "UX_dqj_core",
                table: "dictionary_query_jobs",
                columns: new[] { "operation_id", "candidate_id", "stage" },
                unique: true,
                filter: "purpose='core'");

            migrationBuilder.CreateIndex(
                name: "UX_dqj_owner_stage",
                table: "dictionary_query_jobs",
                columns: new[] { "operation_id", "word_lexeme_id", "purpose", "stage" },
                unique: true,
                filter: "purpose IN ('assessment','optional')");

            migrationBuilder.CreateIndex(
                name: "UX_dqj_page",
                table: "dictionary_query_jobs",
                columns: new[] { "operation_id", "page_id" },
                unique: true,
                filter: "purpose='discovery'");

            migrationBuilder.CreateIndex(
                name: "UX_dqj_work",
                table: "dictionary_query_jobs",
                column: "work_item_id",
                unique: true,
                filter: "work_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dqo_allocation",
                table: "dictionary_query_operations",
                columns: new[] { "allocation_id", "execution_state" });

            migrationBuilder.CreateIndex(
                name: "IX_dqo_reuse",
                table: "dictionary_query_operations",
                columns: new[] { "normalized_query_text", "query_language_id", "learning_language_id", "reference_language_id", "profile_version", "contract_version", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_dqo_scheduler",
                table: "dictionary_query_operations",
                columns: new[] { "execution_state", "created_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "UX_dqo_active_query",
                table: "dictionary_query_operations",
                columns: new[] { "normalized_query_text", "query_language_id", "learning_language_id", "reference_language_id", "profile_version", "contract_version", "limits_version" },
                unique: true,
                filter: "execution_state IN ('queued','running','suspended')");

            migrationBuilder.CreateIndex(
                name: "UX_dqp_sequence",
                table: "dictionary_query_pages",
                columns: new[] { "operation_id", "page_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dqr_watermark",
                table: "dictionary_query_results",
                columns: new[] { "operation_id", "visible_revision", "ordinal" });

            migrationBuilder.CreateIndex(
                name: "UX_dqr_ordinal",
                table: "dictionary_query_results",
                columns: new[] { "operation_id", "ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_dqr_owner",
                table: "dictionary_query_results",
                columns: new[] { "operation_id", "word_lexeme_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dictionary_query_attempts");

            migrationBuilder.DropTable(
                name: "dictionary_query_results");

            migrationBuilder.DropTable(
                name: "dictionary_query_jobs");

            migrationBuilder.DropTable(
                name: "dictionary_query_candidates");

            migrationBuilder.DropTable(
                name: "dictionary_query_pages");

            migrationBuilder.DropTable(
                name: "dictionary_query_operations");
        }
    }
}
