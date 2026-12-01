using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations;

public partial class ExpandDictionaryQueryCapacity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_dqo_versions", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqo_bounds", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqp_page", "dictionary_query_pages");
        migrationBuilder.DropCheckConstraint("CK_dqc_ordinal", "dictionary_query_candidates");

        migrationBuilder.AddCheckConstraint("CK_dqo_versions", "dictionary_query_operations", "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version IN ('lexiloop-ai-query-operation-limits-v3', 'lexiloop-ai-query-operation-limits-v3-r2')");
        migrationBuilder.AddCheckConstraint("CK_dqo_bounds", "dictionary_query_operations", "((limits_version = 'lexiloop-ai-query-operation-limits-v3' AND next_page_number BETWEEN 1 AND 5) OR (limits_version = 'lexiloop-ai-query-operation-limits-v3-r2' AND next_page_number BETWEEN 1 AND 17)) AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
        migrationBuilder.AddCheckConstraint("CK_dqp_page", "dictionary_query_pages", "page_number BETWEEN 1 AND 16 AND page_reference = 'page_' || page_number::text");
        migrationBuilder.AddCheckConstraint("CK_dqc_ordinal", "dictionary_query_candidates", "ordinal BETWEEN 1 AND 64");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_dqo_versions", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqo_bounds", "dictionary_query_operations");
        migrationBuilder.DropCheckConstraint("CK_dqp_page", "dictionary_query_pages");
        migrationBuilder.DropCheckConstraint("CK_dqc_ordinal", "dictionary_query_candidates");

        migrationBuilder.AddCheckConstraint("CK_dqo_versions", "dictionary_query_operations", "profile_version = 'de-verb-v1' AND contract_version = 'lexiloop-query-operation-v3' AND limits_version = 'lexiloop-ai-query-operation-limits-v3'");
        migrationBuilder.AddCheckConstraint("CK_dqo_bounds", "dictionary_query_operations", "next_page_number BETWEEN 1 AND 5 AND result_revision >= 0 AND last_result_ordinal BETWEEN 0 AND 4096");
        migrationBuilder.AddCheckConstraint("CK_dqp_page", "dictionary_query_pages", "page_number BETWEEN 1 AND 4 AND page_reference = 'page_' || page_number::text");
        migrationBuilder.AddCheckConstraint("CK_dqc_ordinal", "dictionary_query_candidates", "ordinal BETWEEN 1 AND 16");
    }
}

