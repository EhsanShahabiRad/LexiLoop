using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDictionaryAiSchemaFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM word_lexemes
                        WHERE lexeme_key IS NOT NULL
                        GROUP BY lexeme_key
                        HAVING COUNT(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Cannot enforce global lexeme_key uniqueness: duplicate non-null values exist.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM word_senses
                        WHERE sense_key IS NOT NULL
                        GROUP BY sense_key
                        HAVING COUNT(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Cannot enforce global sense_key uniqueness: duplicate non-null values exist.';
                    END IF;

                    IF EXISTS (
                        SELECT 1
                        FROM word_grammar_profiles
                        GROUP BY word_lexeme_id, profile_type
                        HAVING COUNT(*) > 1
                    ) THEN
                        RAISE EXCEPTION 'Cannot enforce one grammar profile per type and lexeme: duplicate values exist.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_word_lexemes_word_id_lexeme_key",
                table: "word_lexemes");

            migrationBuilder.DropIndex(
                name: "IX_word_senses_word_lexeme_id_sense_key",
                table: "word_senses");

            migrationBuilder.DropIndex(
                name: "IX_word_grammar_profiles_word_lexeme_id_profile_type",
                table: "word_grammar_profiles");

            migrationBuilder.CreateTable(
                name: "dictionary_component_states",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_sense_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reference_language_id = table.Column<Guid>(type: "uuid", nullable: true),
                    component_type = table.Column<string>(type: "text", nullable: false),
                    coverage_status = table.Column<string>(type: "text", nullable: false),
                    review_status = table.Column<string>(type: "text", nullable: false),
                    content_revision = table.Column<int>(type: "integer", nullable: false),
                    reviewed_revision = table.Column<int>(type: "integer", nullable: true),
                    completeness_profile_version = table.Column<string>(type: "text", nullable: false),
                    last_review_source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_reviewed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    next_review_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_component_states", x => x.id);
                    table.CheckConstraint(
                        "CK_dictionary_component_states_content_revision_positive",
                        "\"content_revision\" > 0");
                    table.CheckConstraint(
                        "CK_dictionary_component_states_reviewed_revision_valid",
                        "\"reviewed_revision\" IS NULL OR " +
                        "(\"reviewed_revision\" > 0 AND \"reviewed_revision\" <= \"content_revision\")");
                    table.CheckConstraint(
                        "CK_dictionary_component_states_valid_scope",
                        "((\"component_type\" IN ('sense_inventory', 'grammar_morphology', 'pronunciations') " +
                        "AND \"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL) OR " +
                        "(\"component_type\" IN ('translations', 'examples') " +
                        "AND \"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL) OR " +
                        "(\"component_type\" = 'lexical_relations' AND \"reference_language_id\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_dictionary_component_states_dictionary_sources_last_review_~",
                        column: x => x.last_review_source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_dictionary_component_states_languages_reference_language_id",
                        column: x => x.reference_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dictionary_component_states_word_lexemes_word_lexeme_id",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_dictionary_component_states_word_senses_word_sense_id",
                        column: x => x.word_sense_id,
                        principalTable: "word_senses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_ai_work_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_key = table.Column<string>(type: "text", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    component_state_id = table.Column<Guid>(type: "uuid", nullable: true),
                    learning_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    query_language_id = table.Column<Guid>(type: "uuid", nullable: true),
                    normalized_query_text = table.Column<string>(type: "text", nullable: true),
                    requested_content_revision = table.Column<int>(type: "integer", nullable: true),
                    schema_version = table.Column<string>(type: "text", nullable: false),
                    completeness_profile_version = table.Column<string>(type: "text", nullable: true),
                    provider_source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_token = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_expires_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    last_failure_code = table.Column<string>(type: "text", nullable: true),
                    started_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    retention_expires_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_ai_work_items", x => x.id);
                    table.CheckConstraint(
                        "CK_dictionary_ai_work_items_attempt_count_non_negative",
                        "\"attempt_count\" >= 0");
                    table.ForeignKey(
                        name: "FK_dictionary_ai_work_items_dictionary_component_states_compon~",
                        column: x => x.component_state_id,
                        principalTable: "dictionary_component_states",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_dictionary_ai_work_items_dictionary_sources_provider_source~",
                        column: x => x.provider_source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_dictionary_ai_work_items_languages_learning_language_id",
                        column: x => x.learning_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dictionary_ai_work_items_languages_query_language_id",
                        column: x => x.query_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dictionary_ai_work_items_languages_reference_language_id",
                        column: x => x.reference_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_word_lexemes_lexeme_key",
                table: "word_lexemes",
                column: "lexeme_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_word_senses_sense_key",
                table: "word_senses",
                column: "sense_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_word_grammar_profiles_word_lexeme_id_profile_type",
                table: "word_grammar_profiles",
                columns: new[] { "word_lexeme_id", "profile_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_component_states_coverage_status_review_status",
                table: "dictionary_component_states",
                columns: new[] { "coverage_status", "review_status" });

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_component_states_next_review_at_utc",
                table: "dictionary_component_states",
                column: "next_review_at_utc");

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_component_states_word_lexeme_id_component_type",
                table: "dictionary_component_states",
                columns: new[] { "word_lexeme_id", "component_type" },
                unique: true,
                filter: "\"word_sense_id\" IS NULL AND \"reference_language_id\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_component_states_word_sense_id_component_type",
                table: "dictionary_component_states",
                columns: new[] { "word_sense_id", "component_type" },
                unique: true,
                filter: "\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_component_states_word_sense_id_reference_languag~",
                table: "dictionary_component_states",
                columns: new[] { "word_sense_id", "reference_language_id", "component_type" },
                unique: true,
                filter: "\"word_sense_id\" IS NOT NULL AND \"reference_language_id\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_ai_work_items_component_state_id_status",
                table: "dictionary_ai_work_items",
                columns: new[] { "component_state_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_ai_work_items_operation_key",
                table: "dictionary_ai_work_items",
                column: "operation_key",
                unique: true,
                filter: "\"status\" IN ('pending', 'in_progress')");

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_ai_work_items_retention_expires_at_utc",
                table: "dictionary_ai_work_items",
                column: "retention_expires_at_utc");

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_ai_work_items_stage_status",
                table: "dictionary_ai_work_items",
                columns: new[] { "stage", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_ai_work_items_status_lease_expires_at_utc",
                table: "dictionary_ai_work_items",
                columns: new[] { "status", "lease_expires_at_utc" });

            migrationBuilder.Sql(
                """
                INSERT INTO dictionary_component_states (
                    id,
                    word_lexeme_id,
                    word_sense_id,
                    reference_language_id,
                    component_type,
                    coverage_status,
                    review_status,
                    content_revision,
                    reviewed_revision,
                    completeness_profile_version,
                    last_review_source_id,
                    last_reviewed_at_utc,
                    next_review_at_utc,
                    created_at_utc,
                    updated_at_utc
                )
                SELECT
                    gen_random_uuid(),
                    lexeme.id,
                    NULL,
                    NULL,
                    component.component_type,
                    CASE component.component_type
                        WHEN 'sense_inventory' THEN CASE WHEN EXISTS (
                            SELECT 1 FROM word_senses AS sense
                            WHERE sense.word_lexeme_id = lexeme.id
                        ) THEN 'partial' ELSE 'missing' END
                        WHEN 'grammar_morphology' THEN CASE WHEN EXISTS (
                            SELECT 1 FROM word_forms AS form
                            WHERE form.word_lexeme_id = lexeme.id
                        ) OR EXISTS (
                            SELECT 1 FROM word_grammar_profiles AS profile
                            WHERE profile.word_lexeme_id = lexeme.id
                        ) THEN 'partial' ELSE 'missing' END
                        WHEN 'lexical_relations' THEN CASE WHEN EXISTS (
                            SELECT 1 FROM lexical_relations AS relation
                            WHERE relation.source_word_lexeme_id = lexeme.id
                        ) THEN 'partial' ELSE 'missing' END
                        WHEN 'pronunciations' THEN CASE WHEN EXISTS (
                            SELECT 1 FROM pronunciations AS pronunciation
                            WHERE pronunciation.word_lexeme_id = lexeme.id
                        ) THEN 'partial' ELSE 'missing' END
                    END,
                    'unreviewed',
                    1,
                    NULL,
                    'legacy-import-v1',
                    NULL,
                    NULL,
                    NULL,
                    CURRENT_TIMESTAMP,
                    CURRENT_TIMESTAMP
                FROM word_lexemes AS lexeme
                CROSS JOIN (
                    VALUES
                        ('sense_inventory'),
                        ('grammar_morphology'),
                        ('lexical_relations'),
                        ('pronunciations')
                ) AS component(component_type)
                ON CONFLICT DO NOTHING;

                WITH sense_reference_scopes AS (
                    SELECT DISTINCT
                        sense.id AS word_sense_id,
                        sense.word_lexeme_id,
                        translation.target_language_id AS reference_language_id
                    FROM word_senses AS sense
                    INNER JOIN sense_translations AS translation
                        ON translation.sense_id = sense.id
                )
                INSERT INTO dictionary_component_states (
                    id,
                    word_lexeme_id,
                    word_sense_id,
                    reference_language_id,
                    component_type,
                    coverage_status,
                    review_status,
                    content_revision,
                    reviewed_revision,
                    completeness_profile_version,
                    last_review_source_id,
                    last_reviewed_at_utc,
                    next_review_at_utc,
                    created_at_utc,
                    updated_at_utc
                )
                SELECT
                    gen_random_uuid(),
                    scope.word_lexeme_id,
                    scope.word_sense_id,
                    scope.reference_language_id,
                    component.component_type,
                    CASE
                        WHEN component.component_type = 'translations' THEN 'partial'
                        WHEN EXISTS (
                            SELECT 1
                            FROM example_sentences AS example
                            LEFT JOIN sense_translations AS example_translation
                                ON example_translation.id = example.sense_translation_id
                            WHERE example.word_lexeme_id = scope.word_lexeme_id
                              AND (
                                  (example.sense_id = scope.word_sense_id
                                   AND example.target_language_id = scope.reference_language_id)
                                  OR
                                  (example_translation.sense_id = scope.word_sense_id
                                   AND example_translation.target_language_id = scope.reference_language_id)
                              )
                        ) THEN 'partial'
                        ELSE 'missing'
                    END,
                    'unreviewed',
                    1,
                    NULL,
                    'legacy-import-v1',
                    NULL,
                    NULL,
                    NULL,
                    CURRENT_TIMESTAMP,
                    CURRENT_TIMESTAMP
                FROM sense_reference_scopes AS scope
                CROSS JOIN (
                    VALUES ('translations'), ('examples')
                ) AS component(component_type)
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dictionary_ai_work_items");

            migrationBuilder.DropTable(
                name: "dictionary_component_states");

            migrationBuilder.DropIndex(
                name: "IX_word_lexemes_lexeme_key",
                table: "word_lexemes");

            migrationBuilder.DropIndex(
                name: "IX_word_senses_sense_key",
                table: "word_senses");

            migrationBuilder.DropIndex(
                name: "IX_word_grammar_profiles_word_lexeme_id_profile_type",
                table: "word_grammar_profiles");

            migrationBuilder.CreateIndex(
                name: "IX_word_lexemes_word_id_lexeme_key",
                table: "word_lexemes",
                columns: new[] { "word_id", "lexeme_key" });

            migrationBuilder.CreateIndex(
                name: "IX_word_senses_word_lexeme_id_sense_key",
                table: "word_senses",
                columns: new[] { "word_lexeme_id", "sense_key" });

            migrationBuilder.CreateIndex(
                name: "IX_word_grammar_profiles_word_lexeme_id_profile_type",
                table: "word_grammar_profiles",
                columns: new[] { "word_lexeme_id", "profile_type" });
        }
    }
}
