using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersistMeaningSourceLanguage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_language_id",
                table: "meanings",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE meanings AS m
                SET source_language_id = w.language_id
                FROM words AS w
                WHERE m.word_id = w.id;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "source_language_id",
                table: "meanings",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_meanings_source_language_id",
                table: "meanings",
                column: "source_language_id");

            migrationBuilder.AddForeignKey(
                name: "FK_meanings_languages_source_language_id",
                table: "meanings",
                column: "source_language_id",
                principalTable: "languages",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_meanings_languages_source_language_id",
                table: "meanings");

            migrationBuilder.DropIndex(
                name: "IX_meanings_source_language_id",
                table: "meanings");

            migrationBuilder.DropColumn(
                name: "source_language_id",
                table: "meanings");
        }
    }
}
