using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LexiLoop.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeitnerReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "leitner_box",
                table: "user_meanings",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_meanings_leitner_box",
                table: "user_meanings",
                sql: "leitner_box >= 1 AND leitner_box <= 5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $ BEGIN
                  IF EXISTS (SELECT 1 FROM user_meanings WHERE leitner_box <> 1) THEN
                    RAISE EXCEPTION 'Cannot remove retained Leitner box progress.';
                  END IF;
                END $;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_meanings_leitner_box",
                table: "user_meanings");

            migrationBuilder.DropColumn(
                name: "leitner_box",
                table: "user_meanings");
        }
    }
}
