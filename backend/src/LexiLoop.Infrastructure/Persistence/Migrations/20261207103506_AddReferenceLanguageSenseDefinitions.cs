using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReferenceLanguageSenseDefinitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states");

            migrationBuilder.CreateTable(
                name: "word_sense_definitions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_sense_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    definition_text = table.Column<string>(type: "text", nullable: false),
                    normalized_definition_text = table.Column<string>(type: "text", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_url = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_sense_definitions", x => x.id);
                    table.CheckConstraint("CK_word_sense_definitions_normalized", "normalized_definition_text = btrim(normalized_definition_text) AND char_length(normalized_definition_text) BETWEEN 1 AND 512");
                    table.CheckConstraint("CK_word_sense_definitions_text", "definition_text = btrim(definition_text) AND char_length(definition_text) BETWEEN 1 AND 512");
                    table.ForeignKey(
                        name: "FK_word_sense_definitions_language",
                        column: x => x.language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_word_sense_definitions_sense",
                        column: x => x.word_sense_id,
                        principalTable: "word_senses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_word_sense_definitions_source",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs",
                sql: "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND ((word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')) OR (stage = 'lexical_relations' AND schema_version IN ('lexiloop-ai-sense-details-v1', 'lexiloop-ai-sense-details-v2') AND word_sense_id IS NOT NULL AND request_key = 'details') OR (stage = 'grammar_morphology' AND schema_version = 'lexiloop-ai-verb-grammar-section-v1' AND ((word_sense_id IS NULL AND (request_key IN ('classification', 'principal_parts') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$')) OR (word_sense_id IS NOT NULL AND request_key = 'sense_valency'))))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states",
                sql: "((\"component_type\" IN ('sense_inventory', 'grammar_morphology', 'pronunciations') AND \"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL) OR (\"component_type\" IN ('translations', 'sense_details', 'sense_definitions', 'examples') AND \"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL) OR (\"component_type\" = 'lexical_relations' AND \"reference_language_id\" IS NULL))");

            migrationBuilder.CreateIndex(
                name: "IX_word_sense_definitions_language",
                table: "word_sense_definitions",
                column: "language_id");

            migrationBuilder.CreateIndex(
                name: "IX_word_sense_definitions_source",
                table: "word_sense_definitions",
                column: "source_id");

            migrationBuilder.CreateIndex(
                name: "UX_word_sense_definitions_scope",
                table: "word_sense_definitions",
                columns: new[] { "word_sense_id", "language_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $guard$
                BEGIN
                    IF EXISTS (SELECT 1 FROM word_sense_definitions)
                        OR EXISTS (SELECT 1 FROM dictionary_component_states WHERE component_type = 'sense_definitions')
                        OR EXISTS (SELECT 1 FROM dictionary_query_jobs WHERE schema_version IN ('lexiloop-ai-verb-core-v2', 'lexiloop-ai-sense-details-v2')) THEN
                        RAISE EXCEPTION 'Cannot remove reference-definition storage while definition content, state or versioned jobs are retained.';
                    END IF;
                END
                $guard$;
                """);
            migrationBuilder.DropTable(
                name: "word_sense_definitions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dqj_shape",
                table: "dictionary_query_jobs",
                sql: "((purpose = 'discovery' AND page_id IS NOT NULL AND candidate_id IS NULL AND word_lexeme_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'query_resolution') OR (purpose = 'core' AND candidate_id IS NOT NULL AND page_id IS NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('sense_inventory', 'translation_completion') AND (stage <> 'translation_completion' OR word_lexeme_id IS NOT NULL)) OR (purpose = 'assessment' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND word_sense_id IS NULL AND request_key = 'owner' AND stage = 'sense_inventory') OR (purpose = 'optional' AND page_id IS NULL AND word_lexeme_id IS NOT NULL AND ((word_sense_id IS NULL AND request_key = 'owner' AND stage IN ('grammar_morphology', 'lexical_relations', 'pronunciation')) OR (stage = 'lexical_relations' AND schema_version = 'lexiloop-ai-sense-details-v1' AND word_sense_id IS NOT NULL AND request_key = 'details') OR (stage = 'grammar_morphology' AND schema_version = 'lexiloop-ai-verb-grammar-section-v1' AND ((word_sense_id IS NULL AND (request_key IN ('classification', 'principal_parts') OR request_key ~ '^active_slot:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+:[a-z0-9_]+$')) OR (word_sense_id IS NOT NULL AND request_key = 'sense_valency'))))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_component_states_valid_scope",
                table: "dictionary_component_states",
                sql: "((\"component_type\" IN ('sense_inventory', 'grammar_morphology', 'pronunciations') AND \"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL) OR (\"component_type\" IN ('translations', 'sense_details', 'examples') AND \"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL) OR (\"component_type\" = 'lexical_relations' AND \"reference_language_id\" IS NULL))");
        }
    }
}
