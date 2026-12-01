using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowCoreQualitySecondCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_dqa_shape",
                table: "dictionary_query_attempts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqa_shape",
                table: "dictionary_query_attempts",
                sql: "((request_kind = 'input_count' AND attempt_number BETWEEN 1 AND 2 AND count_attempt_id IS NULL AND reserved_input_tokens = 0 AND reserved_output_tokens = 0 AND reserved_usd = 0) OR (request_kind = 'generation' AND attempt_number BETWEEN 1 AND 2 AND count_attempt_id IS NOT NULL AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND reserved_input_tokens = counted_input_tokens AND reserved_output_tokens BETWEEN 1 AND 16384))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $quality_downgrade$
                BEGIN
                    IF EXISTS (SELECT 1 FROM dictionary_query_attempts
                        WHERE request_kind = 'input_count' AND attempt_number = 2) THEN
                        RAISE EXCEPTION 'Cannot restore count-attempt-1 constraint while second-count evidence exists; retain history and review downgrade explicitly.';
                    END IF;
                END $quality_downgrade$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "CK_dqa_shape",
                table: "dictionary_query_attempts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqa_shape",
                table: "dictionary_query_attempts",
                sql: "((request_kind = 'input_count' AND attempt_number = 1 AND count_attempt_id IS NULL AND reserved_input_tokens = 0 AND reserved_output_tokens = 0 AND reserved_usd = 0) OR (request_kind = 'generation' AND attempt_number BETWEEN 1 AND 2 AND count_attempt_id IS NOT NULL AND counted_input_tokens IS NOT NULL AND counted_input_tokens BETWEEN 1 AND 16384 AND reserved_input_tokens = counted_input_tokens AND reserved_output_tokens BETWEEN 1 AND 16384))");
        }
    }
}
