using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WikiTerra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExtraTranslationFlags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "translated_extra",
                table: "enemies",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated_extra",
                table: "bosses",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "translated_extra",
                table: "boss_sections",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "translated_extra",
                table: "enemies");

            migrationBuilder.DropColumn(
                name: "translated_extra",
                table: "bosses");

            migrationBuilder.DropColumn(
                name: "translated_extra",
                table: "boss_sections");
        }
    }
}
