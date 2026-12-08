using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTranslationReferenceDefinitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs");

            migrationBuilder.AddColumn<Guid>(
                name: "reference_definition_source_id",
                table: "sense_translations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reference_definition_text",
                table: "sense_translations",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_sense_translations_reference_definition_source_id",
                table: "sense_translations",
                column: "reference_definition_source_id");

            migrationBuilder.AddCheckConstraint(
                name: "CK_sense_translations_reference_definition",
                table: "sense_translations",
                sql: "((reference_definition_text IS NULL AND reference_definition_source_id IS NULL) OR (reference_definition_text IS NOT NULL AND reference_definition_source_id IS NOT NULL AND reference_definition_text = btrim(reference_definition_text) AND char_length(reference_definition_text) BETWEEN 1 AND 512))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs",
                sql: "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND ((word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')) OR (stage = 'lexical_relations' AND schema_version IN ('lexiloop-ai-sense-details-v1', 'lexiloop-ai-sense-details-v2', 'lexiloop-ai-sense-details-v3') AND word_sense_id IS NOT NULL AND request_key = 'details') OR (stage = 'grammar_morphology' AND schema_version = 'lexiloop-ai-verb-grammar-section-v1' AND ((word_sense_id IS NULL AND (request_key IN ('classification', 'principal_parts') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$')) OR (word_sense_id IS NOT NULL AND request_key = 'sense_valency'))))))");

            migrationBuilder.AddForeignKey(
                name: "FK_sense_translations_reference_definition_source",
                table: "sense_translations",
                column: "reference_definition_source_id",
                principalTable: "dictionary_sources",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $ BEGIN
                  IF EXISTS (SELECT 1 FROM sense_translations WHERE reference_definition_text IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM dictionary_query_jobs WHERE schema_version IN ('lexiloop-ai-verb-core-v3', 'lexiloop-ai-sense-details-v3')) THEN
                    RAISE EXCEPTION 'Cannot remove retained translation definitions or v3 work history.';
                  END IF;
                END $;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_sense_translations_reference_definition_source",
                table: "sense_translations");

            migrationBuilder.DropIndex(
                name: "IX_sense_translations_reference_definition_source_id",
                table: "sense_translations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_sense_translations_reference_definition",
                table: "sense_translations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs");

            migrationBuilder.DropColumn(
                name: "reference_definition_source_id",
                table: "sense_translations");

            migrationBuilder.DropColumn(
                name: "reference_definition_text",
                table: "sense_translations");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs",
                sql: "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND ((word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')) OR (stage = 'lexical_relations' AND schema_version IN ('lexiloop-ai-sense-details-v1', 'lexiloop-ai-sense-details-v2') AND word_sense_id IS NOT NULL AND request_key = 'details') OR (stage = 'grammar_morphology' AND schema_version = 'lexiloop-ai-verb-grammar-section-v1' AND ((word_sense_id IS NULL AND (request_key IN ('classification', 'principal_parts') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$')) OR (word_sense_id IS NOT NULL AND request_key = 'sense_valency'))))))");
        }
    }
}
