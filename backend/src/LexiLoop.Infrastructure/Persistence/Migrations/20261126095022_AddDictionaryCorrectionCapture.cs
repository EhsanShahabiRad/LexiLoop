using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDictionaryCorrectionCapture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dictionary_correction_proposals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    word_lexeme_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference_language_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_kind = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    capture_contract_version = table.Column<string>(type: "text", nullable: false),
                    base_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    stale_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    stale_reason_code = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_correction_proposals", x => x.id);
                    table.CheckConstraint("CK_dictionary_correction_proposals_base_object", "jsonb_typeof(base_snapshot) = 'object'");
                    table.CheckConstraint("CK_dictionary_correction_proposals_base_size", "octet_length(base_snapshot::text) <= 131072");
                    table.CheckConstraint("CK_dictionary_correction_proposals_operation", "operation_kind IN ('sense_inventory', 'translation_completion', 'grammar_morphology', 'lexical_relations', 'pronunciation', 'core_coverage')");
                    table.CheckConstraint("CK_dictionary_correction_proposals_stale_state", "((status = 'pending' AND stale_at_utc IS NULL AND stale_reason_code IS NULL) OR (status = 'stale' AND stale_at_utc IS NOT NULL AND stale_reason_code IS NOT NULL AND stale_reason_code IN ('canonical_context_changed', 'profile_changed', 'owner_context_unavailable') AND created_at_utc <= stale_at_utc AND stale_at_utc <= updated_at_utc))");
                    table.CheckConstraint("CK_dictionary_correction_proposals_status", "status IN ('pending', 'stale')");
                    table.CheckConstraint("CK_dictionary_correction_proposals_timestamps", "created_at_utc <= updated_at_utc");
                    table.CheckConstraint("CK_dictionary_correction_proposals_version", "capture_contract_version = 'lexiloop-correction-capture-v1'");
                    table.ForeignKey(
                        name: "FK_dictionary_correction_proposals_lexeme",
                        column: x => x.word_lexeme_id,
                        principalTable: "word_lexemes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dictionary_correction_proposals_reference_language",
                        column: x => x.reference_language_id,
                        principalTable: "languages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_correction_proposal_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_number = table.Column<int>(type: "integer", nullable: false),
                    capture_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin_work_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proposal_payload = table.Column<string>(type: "jsonb", nullable: false),
                    provider_id = table.Column<string>(type: "text", nullable: false),
                    configured_model = table.Column<string>(type: "text", nullable: false),
                    returned_model = table.Column<string>(type: "text", nullable: true),
                    prompt_version = table.Column<string>(type: "text", nullable: false),
                    provider_schema_version = table.Column<string>(type: "text", nullable: false),
                    profile_version = table.Column<string>(type: "text", nullable: false),
                    limits_version = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_correction_proposal_revisions", x => x.id);
                    table.CheckConstraint("CK_dictionary_correction_revisions_limits", "limits_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
                    table.CheckConstraint("CK_dictionary_correction_revisions_model", "configured_model ~ '^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$'");
                    table.CheckConstraint("CK_dictionary_correction_revisions_number", "revision_number BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_dictionary_correction_revisions_payload_object", "jsonb_typeof(proposal_payload) = 'object'");
                    table.CheckConstraint("CK_dictionary_correction_revisions_payload_size", "octet_length(proposal_payload::text) <= 65536");
                    table.CheckConstraint("CK_dictionary_correction_revisions_profile", "profile_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
                    table.CheckConstraint("CK_dictionary_correction_revisions_prompt", "prompt_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
                    table.CheckConstraint("CK_dictionary_correction_revisions_provider", "provider_id ~ '^[A-Za-z][A-Za-z0-9_.-]{0,63}$'");
                    table.CheckConstraint("CK_dictionary_correction_revisions_returned_model", "(returned_model IS NULL OR returned_model ~ '^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$')");
                    table.CheckConstraint("CK_dictionary_correction_revisions_schema", "provider_schema_version ~ '^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$'");
                    table.ForeignKey(
                        name: "FK_dictionary_correction_revisions_proposal",
                        column: x => x.proposal_id,
                        principalTable: "dictionary_correction_proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dictionary_correction_revisions_work",
                        column: x => x.origin_work_item_id,
                        principalTable: "dictionary_ai_work_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_correction_revisions_work",
                table: "dictionary_correction_proposal_revisions",
                column: "origin_work_item_id");

            migrationBuilder.CreateIndex(
                name: "UX_dictionary_correction_revisions_capture",
                table: "dictionary_correction_proposal_revisions",
                column: "capture_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_dictionary_correction_revisions_proposal_revision",
                table: "dictionary_correction_proposal_revisions",
                columns: new[] { "proposal_id", "revision_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_correction_proposals_owner_status",
                table: "dictionary_correction_proposals",
                columns: new[] { "word_lexeme_id", "reference_language_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_correction_proposals_status_created",
                table: "dictionary_correction_proposals",
                columns: new[] { "status", "created_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "UX_dictionary_correction_proposals_pending_scope",
                table: "dictionary_correction_proposals",
                columns: new[] { "word_lexeme_id", "reference_language_id", "operation_kind" },
                unique: true,
                filter: "\"status\" = 'pending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dictionary_correction_proposal_revisions");

            migrationBuilder.DropTable(
                name: "dictionary_correction_proposals");
        }
    }
}
