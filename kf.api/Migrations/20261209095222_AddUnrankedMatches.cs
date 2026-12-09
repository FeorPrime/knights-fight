using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnightFight.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddUnrankedMatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsUnranked",
                table: "Matches",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsUnranked",
                table: "Matches");
        }
    }
}
