using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialLexemeBasedSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dictionary_sources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<string>(type: "text", nullable: true),
                    source_url = table.Column<string>(type: "text", nullable: true),
                    license_name = table.Column<string>(type: "text", nullable: true),
                    license_url = table.Column<string>(type: "text", nullable: true),
                    attribution = table.Column<string>(type: "text", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_sources", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "languages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    native_name = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_languages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "parts_of_speech",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parts_of_speech", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    firebase_uid = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    display_name = table.Column<string>(type: "text", nullable: true),
                    photo_url = table.Column<string>(type: "text", nullable: true),
                    is_email_verified = table.Column<bool>(type: "boolean", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    preferred_source_language_id = table.Column<Guid>(type: "uuid", nullable: true),
                    preferred_target_language_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_login_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                    table.ForeignKey(
                        name: "FK_users_languages_preferred_source_language_id",
                        column: x => x.preferred_source_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_users_languages_preferred_target_language_id",
                        column: x => x.preferred_target_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "words",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    normalized_text = table.Column<string>(type: "text", nullable: false),
                    search_text = table.Column<string>(type: "text", nullable: false),
                    sort_text = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_words", x => x.id);
                    table.ForeignKey(
                        name: "FK_words_languages_language_id",
                        column: x => x.language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_language_pairs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_language_pairs", x => x.id);
                    table.ForeignKey(
                        name: "FK_user_language_pairs_languages_source_language_id",
                        column: x => x.source_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_language_pairs_languages_target_language_id",
                        column: x => x.target_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_language_pairs_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "word_lexemes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_of_speech_id = table.Column<Guid>(type: "uuid", nullable: true),
                    entry_kind = table.Column<string>(type: "text", nullable: false),
                    lexeme_key = table.Column<string>(type: "text", nullable: true),
                    coverage_status = table.Column<string>(type: "text", nullable: true),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_url = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_lexemes", x => x.id);
                    table.ForeignKey(
                        name: "FK_word_lexemes_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_word_lexemes_parts_of_speech_part_of_speech_id",
                        column: x => x.part_of_speech_id,
                        principalTable: "parts_of_speech",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_word_lexemes_words_word_id",
                        column: x => x.word_id,
                        principalTable: "words",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "collections",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_pair_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    normalized_name = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    color = table.Column<string>(type: "text", nullable: true),
                    is_system = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_collections", x => x.id);
                    table.ForeignKey(
                        name: "FK_collections_user_language_pairs_language_pair_id",
                        column: x => x.language_pair_id,
                        principalTable: "user_language_pairs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "word_forms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    form_type = table.Column<string>(type: "text", nullable: false),
                    form_text = table.Column<string>(type: "text", nullable: false),
                    normalized_form_text = table.Column<string>(type: "text", nullable: false),
                    search_text = table.Column<string>(type: "text", nullable: false),
                    tense = table.Column<string>(type: "text", nullable: true),
                    mood = table.Column<string>(type: "text", nullable: true),
                    grammatical_person = table.Column<string>(type: "text", nullable: true),
                    grammatical_number = table.Column<string>(type: "text", nullable: true),
                    grammatical_gender = table.Column<string>(type: "text", nullable: true),
                    grammatical_case = table.Column<string>(type: "text", nullable: true),
                    degree = table.Column<string>(type: "text", nullable: true),
                    grammar_note = table.Column<string>(type: "text", nullable: true),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_forms", x => x.id);
                    table.ForeignKey(
                        name: "FK_word_forms_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_word_forms_word_lexemes_word_lexeme_id",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "word_grammar_profiles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    profile_type = table.Column<string>(type: "text", nullable: false),
                    coverage_status = table.Column<string>(type: "text", nullable: true),
                    article = table.Column<string>(type: "text", nullable: true),
                    grammatical_gender = table.Column<string>(type: "text", nullable: true),
                    primary_auxiliary_verb = table.Column<string>(type: "text", nullable: true),
                    is_irregular = table.Column<bool>(type: "boolean", nullable: true),
                    is_reflexive = table.Column<bool>(type: "boolean", nullable: true),
                    is_separable = table.Column<bool>(type: "boolean", nullable: true),
                    transitivity = table.Column<string>(type: "text", nullable: true),
                    conjugation_class = table.Column<string>(type: "text", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_grammar_profiles", x => x.id);
                    table.ForeignKey(
                        name: "FK_word_grammar_profiles_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_word_grammar_profiles_word_lexemes_word_lexeme_id",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "word_senses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    definition_language_id = table.Column<Guid>(type: "uuid", nullable: true),
                    definition_text = table.Column<string>(type: "text", nullable: true),
                    normalized_definition_text = table.Column<string>(type: "text", nullable: true),
                    usage_note = table.Column<string>(type: "text", nullable: true),
                    register_label = table.Column<string>(type: "text", nullable: true),
                    domain_label = table.Column<string>(type: "text", nullable: true),
                    sense_key = table.Column<string>(type: "text", nullable: true),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_url = table.Column<string>(type: "text", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_word_senses", x => x.id);
                    table.ForeignKey(
                        name: "FK_word_senses_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_word_senses_languages_definition_language_id",
                        column: x => x.definition_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_word_senses_word_lexemes_word_lexeme_id",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "collection_tags",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    collection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    normalized_name = table.Column<string>(type: "text", nullable: false),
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
                name: "pronunciations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_form_id = table.Column<Guid>(type: "uuid", nullable: true),
                    language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    normalized_text = table.Column<string>(type: "text", nullable: false),
                    ipa = table.Column<string>(type: "text", nullable: true),
                    accent = table.Column<string>(type: "text", nullable: true),
                    region = table.Column<string>(type: "text", nullable: true),
                    audio_url = table.Column<string>(type: "text", nullable: true),
                    audio_format = table.Column<string>(type: "text", nullable: true),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pronunciations", x => x.id);
                    table.ForeignKey(
                        name: "FK_pronunciations_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_pronunciations_languages_language_id",
                        column: x => x.language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pronunciations_word_forms_word_form_id",
                        column: x => x.word_form_id,
                        principalTable: "word_forms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_pronunciations_word_lexemes_word_lexeme_id",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lexical_relations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_sense_id = table.Column<Guid>(type: "uuid", nullable: true),
                    relation_type = table.Column<string>(type: "text", nullable: false),
                    target_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_text = table.Column<string>(type: "text", nullable: false),
                    normalized_target_text = table.Column<string>(type: "text", nullable: false),
                    target_search_text = table.Column<string>(type: "text", nullable: false),
                    target_word_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_sense_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolution_status = table.Column<string>(type: "text", nullable: false),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lexical_relations", x => x.id);
                    table.ForeignKey(
                        name: "FK_lexical_relations_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_lexical_relations_languages_target_language_id",
                        column: x => x.target_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_lexical_relations_word_lexemes_source_word_lexeme_id",
                        column: x => x.source_word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_lexical_relations_word_lexemes_target_word_lexeme_id",
                        column: x => x.target_word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_lexical_relations_word_senses_source_sense_id",
                        column: x => x.source_sense_id,
                        principalTable: "word_senses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_lexical_relations_word_senses_target_sense_id",
                        column: x => x.target_sense_id,
                        principalTable: "word_senses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_lexical_relations_words_target_word_id",
                        column: x => x.target_word_id,
                        principalTable: "words",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "sense_translations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sense_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_word_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: true),
                    translation_text = table.Column<string>(type: "text", nullable: false),
                    normalized_translation_text = table.Column<string>(type: "text", nullable: false),
                    search_translation_text = table.Column<string>(type: "text", nullable: false),
                    usage_note = table.Column<string>(type: "text", nullable: true),
                    register_label = table.Column<string>(type: "text", nullable: true),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sense_translations", x => x.id);
                    table.ForeignKey(
                        name: "FK_sense_translations_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_sense_translations_languages_target_language_id",
                        column: x => x.target_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sense_translations_word_lexemes_target_word_lexeme_id",
                        column: x => x.target_word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_sense_translations_word_senses_sense_id",
                        column: x => x.sense_id,
                        principalTable: "word_senses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_sense_translations_words_target_word_id",
                        column: x => x.target_word_id,
                        principalTable: "words",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "example_sentences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sense_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sense_translation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_sentence = table.Column<string>(type: "text", nullable: false),
                    normalized_source_sentence = table.Column<string>(type: "text", nullable: false),
                    target_language_id = table.Column<Guid>(type: "uuid", nullable: true),
                    translated_sentence = table.Column<string>(type: "text", nullable: true),
                    normalized_translated_sentence = table.Column<string>(type: "text", nullable: true),
                    difficulty_level = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    features_json = table.Column<string>(type: "jsonb", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_example_sentences", x => x.id);
                    table.ForeignKey(
                        name: "FK_example_sentences_dictionary_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "dictionary_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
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
                        name: "FK_example_sentences_sense_translations_sense_translation_id",
                        column: x => x.sense_translation_id,
                        principalTable: "sense_translations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_example_sentences_word_lexemes_word_lexeme_id",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_example_sentences_word_senses_sense_id",
                        column: x => x.sense_id,
                        principalTable: "word_senses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "user_meanings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_pair_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sense_translation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    learning_status = table.Column<string>(type: "text", nullable: false),
                    review_count = table.Column<int>(type: "integer", nullable: false),
                    correct_count = table.Column<int>(type: "integer", nullable: false),
                    incorrect_count = table.Column<int>(type: "integer", nullable: false),
                    last_reviewed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    next_review_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    added_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_meanings", x => x.id);
                    table.ForeignKey(
                        name: "FK_user_meanings_sense_translations_sense_translation_id",
                        column: x => x.sense_translation_id,
                        principalTable: "sense_translations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_meanings_user_language_pairs_language_pair_id",
                        column: x => x.language_pair_id,
                        principalTable: "user_language_pairs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "collection_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    collection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_meaning_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_collection_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_collection_items_collections_collection_id",
                        column: x => x.collection_id,
                        principalTable: "collections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_collection_items_user_meanings_user_meaning_id",
                        column: x => x.user_meaning_id,
                        principalTable: "user_meanings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "languages",
                columns: new[] { "id", "code", "created_at_utc", "is_active", "name", "native_name", "sort_order", "updated_at_utc" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-1111-111111111111"), "en", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), true, "English", "English", 1, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("22222222-2222-2222-2222-222222222222"), "de", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), true, "German", "Deutsch", 2, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.InsertData(
                table: "parts_of_speech",
                columns: new[] { "id", "code", "created_at_utc", "name", "sort_order", "updated_at_utc" },
                values: new object[,]
                {
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"), "noun", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Noun", 6, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2"), "verb", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Verb", 7, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3"), "adjective", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Adjective", 1, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4"), "adverb", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Adverb", 2, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"), "interjection", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Interjection", 3, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2"), "numeral", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Numeral", 4, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3"), "pronoun", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Pronoun", 5, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb4"), "adposition", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Adposition", 8, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb5"), "function_word", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Function word", 9, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb6"), "phrase", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Phrase", 10, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_collection_items_collection_id_user_meaning_id",
                table: "collection_items",
                columns: new[] { "collection_id", "user_meaning_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_collection_tags_collection_id_normalized_name",
                table: "collection_tags",
                columns: new[] { "collection_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_collections_language_pair_id_normalized_name",
                table: "collections",
                columns: new[] { "language_pair_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_sources_name_version",
                table: "dictionary_sources",
                columns: new[] { "name", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_example_sentences_sense_id_normalized_source_sentence_targe~",
                table: "example_sentences",
                columns: new[] { "sense_id", "normalized_source_sentence", "target_language_id" });

            migrationBuilder.CreateIndex(
                name: "IX_example_sentences_sense_translation_id",
                table: "example_sentences",
                column: "sense_translation_id");

            migrationBuilder.CreateIndex(
                name: "IX_example_sentences_word_lexeme_id_display_order",
                table: "example_sentences",
                columns: new[] { "word_lexeme_id", "display_order" });

            migrationBuilder.CreateIndex(
                name: "IX_languages_code",
                table: "languages",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lexical_relations_resolution_status",
                table: "lexical_relations",
                column: "resolution_status");

            migrationBuilder.CreateIndex(
                name: "IX_lexical_relations_source_sense_id_relation_type",
                table: "lexical_relations",
                columns: new[] { "source_sense_id", "relation_type" });

            migrationBuilder.CreateIndex(
                name: "IX_lexical_relations_source_word_lexeme_id_relation_type",
                table: "lexical_relations",
                columns: new[] { "source_word_lexeme_id", "relation_type" });

            migrationBuilder.CreateIndex(
                name: "IX_lexical_relations_target_language_id_target_search_text",
                table: "lexical_relations",
                columns: new[] { "target_language_id", "target_search_text" });

            migrationBuilder.CreateIndex(
                name: "IX_lexical_relations_target_word_id",
                table: "lexical_relations",
                column: "target_word_id");

            migrationBuilder.CreateIndex(
                name: "IX_lexical_relations_target_word_lexeme_id",
                table: "lexical_relations",
                column: "target_word_lexeme_id");

            migrationBuilder.CreateIndex(
                name: "IX_parts_of_speech_code",
                table: "parts_of_speech",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pronunciations_language_id_normalized_text",
                table: "pronunciations",
                columns: new[] { "language_id", "normalized_text" });

            migrationBuilder.CreateIndex(
                name: "IX_pronunciations_word_form_id",
                table: "pronunciations",
                column: "word_form_id");

            migrationBuilder.CreateIndex(
                name: "IX_pronunciations_word_lexeme_id_normalized_text_ipa",
                table: "pronunciations",
                columns: new[] { "word_lexeme_id", "normalized_text", "ipa" });

            migrationBuilder.CreateIndex(
                name: "IX_sense_translations_sense_id_target_language_id_normalized_t~",
                table: "sense_translations",
                columns: new[] { "sense_id", "target_language_id", "normalized_translation_text" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sense_translations_target_language_id_search_translation_te~",
                table: "sense_translations",
                columns: new[] { "target_language_id", "search_translation_text" });

            migrationBuilder.CreateIndex(
                name: "IX_sense_translations_target_word_id",
                table: "sense_translations",
                column: "target_word_id");

            migrationBuilder.CreateIndex(
                name: "IX_sense_translations_target_word_lexeme_id",
                table: "sense_translations",
                column: "target_word_lexeme_id");

            migrationBuilder.CreateIndex(
                name: "IX_user_language_pairs_user_id_source_language_id_target_langu~",
                table: "user_language_pairs",
                columns: new[] { "user_id", "source_language_id", "target_language_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_meanings_language_pair_id_sense_translation_id",
                table: "user_meanings",
                columns: new[] { "language_pair_id", "sense_translation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_users_email",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_users_firebase_uid",
                table: "users",
                column: "firebase_uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_word_forms_search_text",
                table: "word_forms",
                column: "search_text");

            migrationBuilder.CreateIndex(
                name: "IX_word_forms_word_lexeme_id_display_order",
                table: "word_forms",
                columns: new[] { "word_lexeme_id", "display_order" });

            migrationBuilder.CreateIndex(
                name: "IX_word_forms_word_lexeme_id_form_type_normalized_form_text",
                table: "word_forms",
                columns: new[] { "word_lexeme_id", "form_type", "normalized_form_text" });

            migrationBuilder.CreateIndex(
                name: "IX_word_grammar_profiles_word_lexeme_id_coverage_status",
                table: "word_grammar_profiles",
                columns: new[] { "word_lexeme_id", "coverage_status" });

            migrationBuilder.CreateIndex(
                name: "IX_word_grammar_profiles_word_lexeme_id_profile_type",
                table: "word_grammar_profiles",
                columns: new[] { "word_lexeme_id", "profile_type" });

            migrationBuilder.CreateIndex(
                name: "IX_word_lexemes_word_id_display_order",
                table: "word_lexemes",
                columns: new[] { "word_id", "display_order" });

            migrationBuilder.CreateIndex(
                name: "IX_word_lexemes_word_id_lexeme_key",
                table: "word_lexemes",
                columns: new[] { "word_id", "lexeme_key" });

            migrationBuilder.CreateIndex(
                name: "IX_word_lexemes_word_id_part_of_speech_id_entry_kind",
                table: "word_lexemes",
                columns: new[] { "word_id", "part_of_speech_id", "entry_kind" });

            migrationBuilder.CreateIndex(
                name: "IX_word_senses_word_lexeme_id_display_order",
                table: "word_senses",
                columns: new[] { "word_lexeme_id", "display_order" });

            migrationBuilder.CreateIndex(
                name: "IX_word_senses_word_lexeme_id_sense_key",
                table: "word_senses",
                columns: new[] { "word_lexeme_id", "sense_key" });

            migrationBuilder.CreateIndex(
                name: "IX_words_language_id_normalized_text",
                table: "words",
                columns: new[] { "language_id", "normalized_text" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_words_language_id_search_text",
                table: "words",
                columns: new[] { "language_id", "search_text" });

            migrationBuilder.CreateIndex(
                name: "IX_words_language_id_sort_text",
                table: "words",
                columns: new[] { "language_id", "sort_text" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "collection_items");

            migrationBuilder.DropTable(
                name: "collection_tags");

            migrationBuilder.DropTable(
                name: "example_sentences");

            migrationBuilder.DropTable(
                name: "lexical_relations");

            migrationBuilder.DropTable(
                name: "pronunciations");

            migrationBuilder.DropTable(
                name: "word_grammar_profiles");

            migrationBuilder.DropTable(
                name: "user_meanings");

            migrationBuilder.DropTable(
                name: "collections");

            migrationBuilder.DropTable(
                name: "word_forms");

            migrationBuilder.DropTable(
                name: "sense_translations");

            migrationBuilder.DropTable(
                name: "user_language_pairs");

            migrationBuilder.DropTable(
                name: "word_senses");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "word_lexemes");

            migrationBuilder.DropTable(
                name: "dictionary_sources");

            migrationBuilder.DropTable(
                name: "parts_of_speech");

            migrationBuilder.DropTable(
                name: "words");

            migrationBuilder.DropTable(
                name: "languages");
        }
    }
}
