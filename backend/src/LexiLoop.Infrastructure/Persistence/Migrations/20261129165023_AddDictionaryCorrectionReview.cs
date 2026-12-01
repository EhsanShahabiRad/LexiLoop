using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDictionaryCorrectionReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_dictionary_correction_proposals_pending_scope",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_correction_proposals_stale_state",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_correction_proposals_status",
                table: "dictionary_correction_proposals");

            migrationBuilder.AddColumn<int>(
                name: "review_version",
                table: "dictionary_correction_proposals",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "selected_review_revision_id",
                table: "dictionary_correction_proposals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_dcr_observation_owner",
                table: "dictionary_correction_proposal_revisions",
                columns: new[] { "proposal_id", "id" });

            migrationBuilder.CreateTable(
                name: "dictionary_correction_review_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observation_revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_number = table.Column<int>(type: "integer", nullable: false),
                    patch_contract_version = table.Column<string>(type: "text", nullable: false),
                    base_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    patch_payload = table.Column<string>(type: "jsonb", nullable: false),
                    actor_kind = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<string>(type: "text", nullable: false),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_correction_review_revisions", x => x.id);
                    table.UniqueConstraint("AK_dcrr_owner", x => new { x.proposal_id, x.id });
                    table.CheckConstraint("CK_dcrr_actor", "(actor_kind IN ('windows_sid','authenticated_user') AND char_length(actor_id) BETWEEN 1 AND 256 AND actor_id = btrim(actor_id) AND actor_id !~ '[[:cntrl:]]' AND (actor_kind <> 'windows_sid' OR actor_id ~ '^S-1-[0-9-]+$'))");
                    table.CheckConstraint("CK_dcrr_base_object", "jsonb_typeof(base_snapshot) = 'object'");
                    table.CheckConstraint("CK_dcrr_base_size", "octet_length(base_snapshot::text) <= 131072");
                    table.CheckConstraint("CK_dcrr_number", "revision_number BETWEEN 1 AND 16");
                    table.CheckConstraint("CK_dcrr_patch_object", "jsonb_typeof(patch_payload) = 'object'");
                    table.CheckConstraint("CK_dcrr_patch_size", "octet_length(patch_payload::text) <= 65536");
                    table.CheckConstraint("CK_dcrr_version", "patch_contract_version = 'lexiloop-correction-review-v1'");
                    table.ForeignKey(
                        name: "FK_dcrr_observation",
                        columns: x => new { x.proposal_id, x.observation_revision_id },
                        principalTable: "dictionary_correction_proposal_revisions",
                        principalColumns: new[] { "proposal_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dcrr_proposal",
                        column: x => x.proposal_id,
                        principalTable: "dictionary_correction_proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dictionary_correction_review_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    review_revision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    command_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    expected_version = table.Column<int>(type: "integer", nullable: false),
                    result_version = table.Column<int>(type: "integer", nullable: false),
                    actor_kind = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: true),
                    applied_audit = table.Column<string>(type: "jsonb", nullable: true),
                    created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_correction_review_events", x => x.id);
                    table.CheckConstraint("CK_dcre_action", "action IN ('edited','approved','denied','applied','stale')");
                    table.CheckConstraint("CK_dcre_actor", "(char_length(actor_id) BETWEEN 1 AND 256 AND actor_id = btrim(actor_id) AND actor_id !~ '[[:cntrl:]]' AND ((actor_kind IN ('windows_sid','authenticated_user') AND (actor_kind <> 'windows_sid' OR actor_id ~ '^S-1-[0-9-]+$')) OR (actor_kind = 'system' AND actor_id = 'lexiloop-correction-store' AND action = 'stale')))");
                    table.CheckConstraint("CK_dcre_audit_shape", "((action = 'applied' AND review_revision_id IS NOT NULL AND applied_audit IS NOT NULL AND jsonb_typeof(applied_audit) = 'object') OR (action <> 'applied' AND applied_audit IS NULL))");
                    table.CheckConstraint("CK_dcre_audit_size", "(applied_audit IS NULL OR octet_length(applied_audit::text) <= 262144)");
                    table.CheckConstraint("CK_dcre_reason", "((reason IS NULL OR (char_length(reason) <= 2048 AND char_length(btrim(reason)) >= 1)) AND (action <> 'denied' OR reason IS NOT NULL))");
                    table.CheckConstraint("CK_dcre_review", "(action NOT IN ('edited','approved','applied') OR review_revision_id IS NOT NULL)");
                    table.CheckConstraint("CK_dcre_versions", "(expected_version BETWEEN 1 AND 64 AND result_version = expected_version + 1 AND result_version <= 65)");
                    table.ForeignKey(
                        name: "FK_dcre_proposal",
                        column: x => x.proposal_id,
                        principalTable: "dictionary_correction_proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dcre_review",
                        columns: x => new { x.proposal_id, x.review_revision_id },
                        principalTable: "dictionary_correction_review_revisions",
                        principalColumns: new[] { "proposal_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dcrp_selected_review",
                table: "dictionary_correction_proposals",
                columns: new[] { "id", "selected_review_revision_id" });

            migrationBuilder.CreateIndex(
                name: "UX_dictionary_correction_proposals_pending_scope",
                table: "dictionary_correction_proposals",
                columns: new[] { "word_lexeme_id", "reference_language_id", "operation_kind" },
                unique: true,
                filter: "\"status\" IN ('pending','approved')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dcrp_review_version",
                table: "dictionary_correction_proposals",
                sql: "review_version BETWEEN 1 AND 65");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dcrp_selected_review",
                table: "dictionary_correction_proposals",
                sql: "(status NOT IN ('approved','applied') OR selected_review_revision_id IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_correction_proposals_stale_state",
                table: "dictionary_correction_proposals",
                sql: "((status IN ('pending','approved','denied','applied') AND stale_at_utc IS NULL AND stale_reason_code IS NULL) OR (status = 'stale' AND stale_at_utc IS NOT NULL AND stale_reason_code IS NOT NULL AND stale_reason_code IN ('canonical_context_changed', 'profile_changed', 'owner_context_unavailable') AND created_at_utc <= stale_at_utc AND stale_at_utc <= updated_at_utc))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_correction_proposals_status",
                table: "dictionary_correction_proposals",
                sql: "status IN ('pending', 'approved', 'denied', 'applied', 'stale')");

            migrationBuilder.CreateIndex(
                name: "IX_dcre_history",
                table: "dictionary_correction_review_events",
                columns: new[] { "proposal_id", "created_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_dcre_review",
                table: "dictionary_correction_review_events",
                columns: new[] { "proposal_id", "review_revision_id" });

            migrationBuilder.CreateIndex(
                name: "UX_dcre_command",
                table: "dictionary_correction_review_events",
                column: "command_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_dcre_proposal_version",
                table: "dictionary_correction_review_events",
                columns: new[] { "proposal_id", "result_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dcrr_observation",
                table: "dictionary_correction_review_revisions",
                columns: new[] { "proposal_id", "observation_revision_id" });

            migrationBuilder.CreateIndex(
                name: "UX_dcrr_proposal_revision",
                table: "dictionary_correction_review_revisions",
                columns: new[] { "proposal_id", "revision_number" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_dcrp_selected",
                table: "dictionary_correction_proposals",
                columns: new[] { "id", "selected_review_revision_id" },
                principalTable: "dictionary_correction_review_revisions",
                principalColumns: new[] { "proposal_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $review_history$
                BEGIN
                    IF EXISTS (SELECT 1 FROM dictionary_correction_review_revisions)
                       OR EXISTS (SELECT 1 FROM dictionary_correction_review_events)
                       OR EXISTS (SELECT 1 FROM dictionary_correction_proposals
                                  WHERE status IN ('approved','denied','applied') OR selected_review_revision_id IS NOT NULL)
                    THEN
                        RAISE EXCEPTION 'Review history exists; rollback would destroy immutable correction evidence.';
                    END IF;
                END $review_history$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_dcrp_selected",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropTable(
                name: "dictionary_correction_review_events");

            migrationBuilder.DropTable(
                name: "dictionary_correction_review_revisions");

            migrationBuilder.DropIndex(
                name: "IX_dcrp_selected_review",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropIndex(
                name: "UX_dictionary_correction_proposals_pending_scope",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dcrp_review_version",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dcrp_selected_review",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_correction_proposals_stale_state",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_dictionary_correction_proposals_status",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_dcr_observation_owner",
                table: "dictionary_correction_proposal_revisions");

            migrationBuilder.DropColumn(
                name: "review_version",
                table: "dictionary_correction_proposals");

            migrationBuilder.DropColumn(
                name: "selected_review_revision_id",
                table: "dictionary_correction_proposals");

            migrationBuilder.CreateIndex(
                name: "UX_dictionary_correction_proposals_pending_scope",
                table: "dictionary_correction_proposals",
                columns: new[] { "word_lexeme_id", "reference_language_id", "operation_kind" },
                unique: true,
                filter: "\"status\" = 'pending'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_correction_proposals_stale_state",
                table: "dictionary_correction_proposals",
                sql: "((status = 'pending' AND stale_at_utc IS NULL AND stale_reason_code IS NULL) OR (status = 'stale' AND stale_at_utc IS NOT NULL AND stale_reason_code IS NOT NULL AND stale_reason_code IN ('canonical_context_changed', 'profile_changed', 'owner_context_unavailable') AND created_at_utc <= stale_at_utc AND stale_at_utc <= updated_at_utc))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_dictionary_correction_proposals_status",
                table: "dictionary_correction_proposals",
                sql: "status IN ('pending', 'stale')");
        }
    }
}
