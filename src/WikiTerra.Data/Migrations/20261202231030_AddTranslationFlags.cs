using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WikiTerra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTranslationFlags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "translated",
                table: "items",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated",
                table: "enemies",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated",
                table: "bosses",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated",
                table: "boss_trivia",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated",
                table: "boss_tips",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated",
                table: "boss_sections",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated",
                table: "boss_drops",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "translated",
                table: "items");

            migrationBuilder.DropColumn(
                name: "translated",
                table: "enemies");

            migrationBuilder.DropColumn(
                name: "translated",
                table: "bosses");

            migrationBuilder.DropColumn(
                name: "translated",
                table: "boss_trivia");

            migrationBuilder.DropColumn(
                name: "translated",
                table: "boss_tips");

            migrationBuilder.DropColumn(
                name: "translated",
                table: "boss_sections");

            migrationBuilder.DropColumn(
                name: "translated",
                table: "boss_drops");
        }
    }
}
