using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLazyVerbFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_dqp_commit",
                table: "dictionary_query_pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqp_count",
                table: "dictionary_query_pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_bounds",
                table: "dictionary_query_operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_optional",
                table: "dictionary_query_operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_times",
                table: "dictionary_query_operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_versions",
                table: "dictionary_query_operations");

            migrationBuilder.DropIndex(
                name: "UX_dqj_owner_stage",
                table: "dictionary_query_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states");

            migrationBuilder.AddColumn<string>(
                name: "page_kind",
                table: "dictionary_query_pages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "request_key",
                table: "dictionary_query_jobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "word_sense_id",
                table: "dictionary_query_jobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("UPDATE dictionary_query_pages SET page_kind = 'discovery';");
            migrationBuilder.Sql("UPDATE dictionary_query_jobs SET request_key = 'owner';");
            migrationBuilder.AlterColumn<string>(name: "page_kind", table: "dictionary_query_pages", type: "text",
                nullable: false, oldClrType: typeof(string), oldType: "text", oldNullable: true);
            migrationBuilder.AlterColumn<string>(name: "request_key", table: "dictionary_query_jobs", type: "text",
                nullable: false, oldClrType: typeof(string), oldType: "text", oldNullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_word_senses_owner_id",
                table: "word_senses",
                columns: new[] { "word_lexeme_id", "id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqp_commit",
                table: "dictionary_query_pages",
                sql: "((state = 'committed' AND committed_at_utc IS NOT NULL AND committed_at_utc >= created_at_utc AND continuation IS NOT NULL AND continuation IN ('more', 'exhausted') AND (candidate_count > 0 OR (page_kind = 'verb_core' AND duplicate_count > 0) OR continuation = 'exhausted')) OR (state <> 'committed' AND committed_at_utc IS NULL AND continuation IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqp_count",
                table: "dictionary_query_pages",
                sql: "candidate_count >= 0 AND duplicate_count >= 0 AND candidate_count + duplicate_count <= 4 AND (state <> 'committed' OR (page_kind = 'discovery' AND ((continuation = 'more' AND candidate_count = 4 AND duplicate_count = 0) OR (continuation = 'exhausted' AND (candidate_count > 0 OR duplicate_count = 0)))) OR (page_kind = 'verb_core' AND ((continuation = 'more' AND candidate_count + duplicate_count > 0) OR continuation = 'exhausted')))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqp_kind",
                table: "dictionary_query_pages",
                sql: "page_kind IN ('discovery', 'verb_core')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_bounds",
                table: "dictionary_query_operations",
                sql: "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version IN ('lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5') AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_optional",
                table: "dictionary_query_operations",
                sql: "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + CASE WHEN limits_version IN ('lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5') THEN interval '2400 seconds' WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r3' THEN interval '600 seconds' ELSE interval '180 seconds' END, expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_times",
                table: "dictionary_query_operations",
                sql: "requested_at_utc <= created_at_utc AND created_at_utc <= updated_at_utc AND expires_at_utc = requested_at_utc + CASE WHEN limits_version IN ('lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5') THEN interval '4800 seconds' ELSE interval '900 seconds' END AND (first_usable_at_utc IS NULL OR (first_usable_at_utc >= created_at_utc AND first_usable_at_utc <= expires_at_utc)) AND (discovery_completed_at_utc IS NULL OR (discovery_completed_at_utc >= created_at_utc AND discovery_completed_at_utc <= expires_at_utc)) AND (core_completed_at_utc IS NULL OR (core_completed_at_utc >= created_at_utc AND core_completed_at_utc <= expires_at_utc)) AND (closed_at_utc IS NULL OR (closed_at_utc >= created_at_utc AND closed_at_utc <= updated_at_utc))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_versions",
                table: "dictionary_query_operations",
                sql: "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4', 'lexiloop-ai-query-operation-limits-v3-r5')");

            migrationBuilder.Sql("""CREATE UNIQUE INDEX "UX_dqj_owner_stage" ON dictionary_query_jobs (operation_id, word_lexeme_id, purpose, stage, COALESCE(word_sense_id, '00000000-0000-0000-0000-000000000000'::uuid), request_key) WHERE purpose IN ('assessment','optional');""");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqj_request_key",
                table: "dictionary_query_jobs",
                sql: "(char_length(request_key) BETWEEN 1 AND 128 AND octet_length(request_key) = char_length(request_key) AND (request_key IN ('owner', 'details', 'classification', 'principal_parts', 'sense_valency') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs",
                sql: "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND ((word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')) OR (stage = 'lexical_relations' AND schema_version = 'lexiloop-ai-sense-details-v1' AND word_sense_id IS NOT NULL AND request_key = 'details') OR (stage = 'grammar_morphology' AND schema_version = 'lexiloop-ai-verb-grammar-section-v1' AND ((word_sense_id IS NULL AND (request_key IN ('classification', 'principal_parts') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$')) OR (word_sense_id IS NOT NULL AND request_key = 'sense_valency'))))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states",
                sql: "((\"component_type\" IN ('sense_inventory', 'grammar_morphology', 'pronunciations') AND \"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL) OR (\"component_type\" IN ('translations', 'sense_details', 'examples') AND \"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL) OR (\"component_type\" = 'lexical_relations' AND \"reference_language_id\" IS NULL))");

            migrationBuilder.AddForeignKey(
                name: "FK_dq_jobs_sense_owner",
                table: "dictionary_query_jobs",
                columns: new[] { "word_lexeme_id", "word_sense_id" },
                principalTable: "word_senses",
                principalColumns: new[] { "word_lexeme_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM dictionary_query_operations WHERE limits_version = 'lexiloop-ai-query-operation-limits-v3-r5') " +
                "OR EXISTS (SELECT 1 FROM dictionary_query_pages WHERE page_kind <> 'discovery') " +
                "OR EXISTS (SELECT 1 FROM dictionary_query_jobs WHERE word_sense_id IS NOT NULL OR request_key <> 'owner') " +
                "OR EXISTS (SELECT 1 FROM dictionary_component_states WHERE component_type = 'sense_details') " +
                "THEN RAISE EXCEPTION 'Cannot downgrade while lazy flow history exists.'; END IF; END $$;");
            migrationBuilder.DropForeignKey(
                name: "FK_dq_jobs_sense_owner",
                table: "dictionary_query_jobs");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_word_senses_owner_id",
                table: "word_senses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqp_commit",
                table: "dictionary_query_pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqp_count",
                table: "dictionary_query_pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqp_kind",
                table: "dictionary_query_pages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_bounds",
                table: "dictionary_query_operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_optional",
                table: "dictionary_query_operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_times",
                table: "dictionary_query_operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqo_versions",
                table: "dictionary_query_operations");

            migrationBuilder.DropIndex(
                name: "UX_dqj_owner_stage",
                table: "dictionary_query_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqj_request_key",
                table: "dictionary_query_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states");

            migrationBuilder.DropColumn(
                name: "page_kind",
                table: "dictionary_query_pages");

            migrationBuilder.DropColumn(
                name: "request_key",
                table: "dictionary_query_jobs");

            migrationBuilder.DropColumn(
                name: "word_sense_id",
                table: "dictionary_query_jobs");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqp_commit",
                table: "dictionary_query_pages",
                sql: "((state = 'committed' AND committed_at_utc IS NOT NULL AND committed_at_utc >= created_at_utc AND continuation IS NOT NULL AND continuation IN ('more', 'exhausted') AND (candidate_count > 0 OR continuation = 'exhausted')) OR (state <> 'committed' AND committed_at_utc IS NULL AND continuation IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqp_count",
                table: "dictionary_query_pages",
                sql: "candidate_count >= 0 AND duplicate_count >= 0 AND candidate_count + duplicate_count <= 4 AND (state <> 'committed' OR ((continuation = 'more' AND candidate_count = 4 AND duplicate_count = 0) OR (continuation = 'exhausted' AND (candidate_count > 0 OR duplicate_count = 0))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_bounds",
                table: "dictionary_query_operations",
                sql: "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version IN ('lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4') AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_optional",
                table: "dictionary_query_operations",
                sql: "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r4' THEN interval '2400 seconds' WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r3' THEN interval '600 seconds' ELSE interval '180 seconds' END, expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_times",
                table: "dictionary_query_operations",
                sql: "requested_at_utc <= created_at_utc AND created_at_utc <= updated_at_utc AND expires_at_utc = requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r4' THEN interval '4800 seconds' ELSE interval '900 seconds' END AND (first_usable_at_utc IS NULL OR (first_usable_at_utc >= created_at_utc AND first_usable_at_utc <= expires_at_utc)) AND (discovery_completed_at_utc IS NULL OR (discovery_completed_at_utc >= created_at_utc AND discovery_completed_at_utc <= expires_at_utc)) AND (core_completed_at_utc IS NULL OR (core_completed_at_utc >= created_at_utc AND core_completed_at_utc <= expires_at_utc)) AND (closed_at_utc IS NULL OR (closed_at_utc >= created_at_utc AND closed_at_utc <= updated_at_utc))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqo_versions",
                table: "dictionary_query_operations",
                sql: "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4')");

            migrationBuilder.CreateIndex(
                name: "UX_dqj_owner_stage",
                table: "dictionary_query_jobs",
                columns: new[] { "operation_id", "word_lexeme_id", "purpose", "stage" },
                unique: true,
                filter: "purpose IN ('assessment','optional')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs",
                sql: "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states",
                sql: "((\"component_type\" IN ('sense_inventory', 'grammar_morphology', 'pronunciations') AND \"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL) OR (\"component_type\" IN ('translations', 'examples') AND \"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL) OR (\"component_type\" = 'lexical_relations' AND \"reference_language_id\" IS NULL))");
        }
    }
}
