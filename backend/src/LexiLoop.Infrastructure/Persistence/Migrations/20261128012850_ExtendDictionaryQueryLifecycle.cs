using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations;

public partial class ExtendDictionaryQueryLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_versions", table: "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_bounds", table: "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_times", table: "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_optional", table: "dictionary_query_operations");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_versions", table: "dictionary_query_operations",
            sql: "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4')");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_bounds", table: "dictionary_query_operations",
            sql: "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version IN ('lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3', 'lexiloop-ai-query-operation-limits-v3-r4') AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_times", table: "dictionary_query_operations",
            sql: "requested_at_utc <= created_at_utc AND created_at_utc <= updated_at_utc AND expires_at_utc = requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r4' THEN interval '4800 seconds' ELSE interval '900 seconds' END AND (first_usable_at_utc IS NULL OR (first_usable_at_utc >= created_at_utc AND first_usable_at_utc <= expires_at_utc)) AND (discovery_completed_at_utc IS NULL OR (discovery_completed_at_utc >= created_at_utc AND discovery_completed_at_utc <= expires_at_utc)) AND (core_completed_at_utc IS NULL OR (core_completed_at_utc >= created_at_utc AND core_completed_at_utc <= expires_at_utc)) AND (closed_at_utc IS NULL OR (closed_at_utc >= created_at_utc AND closed_at_utc <= updated_at_utc))");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_optional", table: "dictionary_query_operations",
            sql: "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r4' THEN interval '2400 seconds' WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r3' THEN interval '600 seconds' ELSE interval '180 seconds' END, expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_versions", table: "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_bounds", table: "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_times", table: "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint(name: "CK_dqo_optional", table: "dictionary_query_operations");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_versions", table: "dictionary_query_operations",
            sql: "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3')");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_bounds", table: "dictionary_query_operations",
            sql: "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version IN ('lexiloop-ai-query-operation-limits-v3-r2', 'lexiloop-ai-query-operation-limits-v3-r3') AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_times", table: "dictionary_query_operations",
            sql: "requested_at_utc <= created_at_utc AND created_at_utc <= updated_at_utc AND expires_at_utc = requested_at_utc + interval '900 seconds' AND (first_usable_at_utc IS NULL OR (first_usable_at_utc >= created_at_utc AND first_usable_at_utc <= expires_at_utc)) AND (discovery_completed_at_utc IS NULL OR (discovery_completed_at_utc >= created_at_utc AND discovery_completed_at_utc <= expires_at_utc)) AND (core_completed_at_utc IS NULL OR (core_completed_at_utc >= created_at_utc AND core_completed_at_utc <= expires_at_utc)) AND (closed_at_utc IS NULL OR (closed_at_utc >= created_at_utc AND closed_at_utc <= updated_at_utc))");
        migrationBuilder.AddCheckConstraint(name: "CK_dqo_optional", table: "dictionary_query_operations",
            sql: "((optional_requested_at_utc IS NULL AND optional_deadline_at_utc IS NULL AND optional_completed_at_utc IS NULL) OR (optional_requested_at_utc IS NOT NULL AND optional_deadline_at_utc IS NOT NULL AND created_at_utc <= optional_requested_at_utc AND optional_requested_at_utc < expires_at_utc AND optional_deadline_at_utc = LEAST(optional_requested_at_utc + CASE WHEN limits_version = 'lexiloop-ai-query-operation-limits-v3-r3' THEN interval '600 seconds' ELSE interval '180 seconds' END, expires_at_utc) AND (optional_completed_at_utc IS NULL OR (optional_completed_at_utc >= optional_requested_at_utc AND optional_completed_at_utc <= optional_deadline_at_utc))))");
    }
}

