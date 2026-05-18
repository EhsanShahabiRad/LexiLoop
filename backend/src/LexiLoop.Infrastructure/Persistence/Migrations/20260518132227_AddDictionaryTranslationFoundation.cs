using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDictionaryTranslationFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "provider_reference",
                table: "meanings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source_provider",
                table: "meanings",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "usage_note",
                table: "meanings",
                type: "text",
                nullable: true);

            migrationBuilder.InsertData(
                table: "parts_of_speech",
                columns: new[] { "id", "code", "created_at_utc", "name", "sort_order", "updated_at_utc" },
                values: new object[] { new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa5"), "unknown", new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc), "Unknown", 99, new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc) });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "parts_of_speech",
                keyColumn: "id",
                keyValue: new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa5"));

            migrationBuilder.DropColumn(
                name: "provider_reference",
                table: "meanings");

            migrationBuilder.DropColumn(
                name: "source_provider",
                table: "meanings");

            migrationBuilder.DropColumn(
                name: "usage_note",
                table: "meanings");
        }
    }
}
