using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations;

public partial class ExtendDictionaryQueryOptionalDeadline : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_dqo_versions", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqo_bounds", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqo_optional", "dictionary_query_operations");

        migrationBuilder.AddCheckConstraint("CK_dqo_versions", "dictionary_query_operations", "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3')");
        migrationBuilder.AddCheckConstraint("CK_dqo_bounds", "dictionary_query_operations", "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version IN ('lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3') AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
        migrationBuilder.AddCheckConstraint("CK_dqo_optional", "dictionary_query_operations", "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r3' THEN interval '600 seconds' ELSE interval '180 seconds' END, expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_dqo_versions", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqo_bounds", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqo_optional", "dictionary_query_operations");

        migrationBuilder.AddCheckConstraint("CK_dqo_versions", "dictionary_query_operations", "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2')");
        migrationBuilder.AddCheckConstraint("CK_dqo_bounds", "dictionary_query_operations", "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version = 'lexiloop-ai-query-operation-limits-v3-r2' AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
        migrationBuilder.AddCheckConstraint("CK_dqo_optional", "dictionary_query_operations", "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + interval '180 seconds', expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");
    }
}

