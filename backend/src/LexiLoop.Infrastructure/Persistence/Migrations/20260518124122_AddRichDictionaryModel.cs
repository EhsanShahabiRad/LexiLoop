using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRichDictionaryModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "collection_tags",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    collection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_collection_tags", x => x.id);
                    table.ForeignKey(
                        name: "FK_collection_tags_collections_collection_id",
                        column: x => x.collection_id,
                        principalTable: "collections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "example_sentences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    meaning_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_sentence = table.Column<string>(type: "text", nullable: false),
                    translated_sentence = table.Column<string>(type: "text", nullable: false),
                    difficulty_level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    source_provider = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    provider_reference = table.Column<string>(type: "text", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_example_sentences", x => x.id);
                    table.ForeignKey(
                        name: "FK_example_sentences_languages_source_language_id",
                        column: x => x.source_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_example_sentences_languages_target_language_id",
                        column: x => x.target_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_example_sentences_meanings_meaning_id",
                        column: x => x.meaning_id,
                        principalTable: "meanings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "word_forms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_of_speech_id = table.Column<Guid>(type: "uuid", nullable: true),
                    form_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    form_text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_form = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tense = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    mood = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    grammatical_person = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    grammatical_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    grammatical_case = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    gender = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_forms", x => x.id);
                    table.ForeignKey(
                        name: "FK_word_forms_parts_of_speech_part_of_speech_id",
                        column: x => x.part_of_speech_id,
                        principalTable: "parts_of_speech",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_word_forms_words_word_id",
                        column: x => x.word_id,
                        principalTable: "words",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "word_grammar_profiles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_of_speech_id = table.Column<Guid>(type: "uuid", nullable: true),
                    article = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    gender = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    plural_form = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    auxiliary_verb = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    comparative_form = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    superlative_form = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    is_irregular = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    grammar_note = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_grammar_profiles", x => x.id);
                    table.ForeignKey(
                        name: "FK_word_grammar_profiles_parts_of_speech_part_of_speech_id",
                        column: x => x.part_of_speech_id,
                        principalTable: "parts_of_speech",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_word_grammar_profiles_words_word_id",
                        column: x => x.word_id,
                        principalTable: "words",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_collection_tags_collection_id_normalized_name",
                table: "collection_tags",
                columns: new[] { "collection_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_example_sentences_meaning_id",
                table: "example_sentences",
                column: "meaning_id");

            migrationBuilder.CreateIndex(
                name: "IX_example_sentences_source_language_id",
                table: "example_sentences",
                column: "source_language_id");

            migrationBuilder.CreateIndex(
                name: "IX_example_sentences_target_language_id",
                table: "example_sentences",
                column: "target_language_id");

            migrationBuilder.CreateIndex(
                name: "IX_word_forms_part_of_speech_id",
                table: "word_forms",
                column: "part_of_speech_id");

            migrationBuilder.CreateIndex(
                name: "IX_word_forms_word_id_form_type_normalized_form_tense_mood_gra~",
                table: "word_forms",
                columns: new[] { "word_id", "form_type", "normalized_form", "tense", "mood", "grammatical_person", "grammatical_number", "grammatical_case", "gender" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_word_grammar_profiles_part_of_speech_id",
                table: "word_grammar_profiles",
                column: "part_of_speech_id");

            migrationBuilder.CreateIndex(
                name: "IX_word_grammar_profiles_word_id",
                table: "word_grammar_profiles",
                column: "word_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_word_grammar_profiles_word_id_part_of_speech_id",
                table: "word_grammar_profiles",
                columns: new[] { "word_id", "part_of_speech_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "collection_tags");

            migrationBuilder.DropTable(
                name: "example_sentences");

            migrationBuilder.DropTable(
                name: "word_forms");

            migrationBuilder.DropTable(
                name: "word_grammar_profiles");
        }
    }
}
