using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "languages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    native_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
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
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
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
                    firebase_uid = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    photo_url = table.Column<string>(type: "text", nullable: true),
                    is_email_verified = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "user"),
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
                    text = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    normalized_text = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    language_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                name: "meanings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_of_speech_id = table.Column<Guid>(type: "uuid", nullable: false),
                    meaning_text = table.Column<string>(type: "text", nullable: false),
                    normalized_meaning = table.Column<string>(type: "text", nullable: false),
                    target_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meanings", x => x.id);
                    table.ForeignKey(
                        name: "FK_meanings_languages_target_language_id",
                        column: x => x.target_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_meanings_parts_of_speech_part_of_speech_id",
                        column: x => x.part_of_speech_id,
                        principalTable: "parts_of_speech",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_meanings_words_word_id",
                        column: x => x.word_id,
                        principalTable: "words",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "collections",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_pair_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "custom"),
                    color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    is_system = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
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
                name: "user_meanings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_pair_id = table.Column<Guid>(type: "uuid", nullable: false),
                    meaning_id = table.Column<Guid>(type: "uuid", nullable: false),
                    learning_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "new"),
                    review_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    correct_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    incorrect_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    last_reviewed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    next_review_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    added_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_meanings", x => x.id);
                    table.ForeignKey(
                        name: "FK_user_meanings_meanings_meaning_id",
                        column: x => x.meaning_id,
                        principalTable: "meanings",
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
                    { new Guid("22222222-2222-2222-2222-222222222222"), "de", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), true, "German", "Deutsch", 2, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("33333333-3333-3333-3333-333333333333"), "fa", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), true, "Persian", "Persian", 3, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.InsertData(
                table: "parts_of_speech",
                columns: new[] { "id", "code", "created_at_utc", "name", "sort_order", "updated_at_utc" },
                values: new object[,]
                {
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1"), "noun", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Noun", 1, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2"), "verb", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Verb", 2, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3"), "adjective", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Adjective", 3, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa4"), "adverb", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Adverb", 4, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_collection_items_collection_id_user_meaning_id",
                table: "collection_items",
                columns: new[] { "collection_id", "user_meaning_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_collection_items_user_meaning_id",
                table: "collection_items",
                column: "user_meaning_id");

            migrationBuilder.CreateIndex(
                name: "IX_collections_language_pair_id_name",
                table: "collections",
                columns: new[] { "language_pair_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_languages_code",
                table: "languages",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_meanings_part_of_speech_id",
                table: "meanings",
                column: "part_of_speech_id");

            migrationBuilder.CreateIndex(
                name: "IX_meanings_target_language_id",
                table: "meanings",
                column: "target_language_id");

            migrationBuilder.CreateIndex(
                name: "IX_meanings_word_id_target_language_id_normalized_meaning_part~",
                table: "meanings",
                columns: new[] { "word_id", "target_language_id", "normalized_meaning", "part_of_speech_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_parts_of_speech_code",
                table: "parts_of_speech",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_parts_of_speech_name",
                table: "parts_of_speech",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_language_pairs_source_language_id",
                table: "user_language_pairs",
                column: "source_language_id");

            migrationBuilder.CreateIndex(
                name: "IX_user_language_pairs_target_language_id",
                table: "user_language_pairs",
                column: "target_language_id");

            migrationBuilder.CreateIndex(
                name: "IX_user_language_pairs_user_id_source_language_id_target_langu~",
                table: "user_language_pairs",
                columns: new[] { "user_id", "source_language_id", "target_language_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_meanings_language_pair_id_meaning_id",
                table: "user_meanings",
                columns: new[] { "language_pair_id", "meaning_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_meanings_meaning_id",
                table: "user_meanings",
                column: "meaning_id");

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
                name: "IX_users_preferred_source_language_id",
                table: "users",
                column: "preferred_source_language_id");

            migrationBuilder.CreateIndex(
                name: "IX_users_preferred_target_language_id",
                table: "users",
                column: "preferred_target_language_id");

            migrationBuilder.CreateIndex(
                name: "IX_words_language_id_normalized_text",
                table: "words",
                columns: new[] { "language_id", "normalized_text" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "collection_items");

            migrationBuilder.DropTable(
                name: "collections");

            migrationBuilder.DropTable(
                name: "user_meanings");

            migrationBuilder.DropTable(
                name: "meanings");

            migrationBuilder.DropTable(
                name: "user_language_pairs");

            migrationBuilder.DropTable(
                name: "parts_of_speech");

            migrationBuilder.DropTable(
                name: "words");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "languages");
        }
    }
}
