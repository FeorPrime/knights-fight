using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnightFight.Api.Migrations
{
    /// <inheritdoc />
    public partial class SupportFourFighterMatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchResults_Outcome",
                table: "MatchResults");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchParticipants_Slot",
                table: "MatchParticipants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchItemUses_Slot",
                table: "MatchItemUses");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchResults_Outcome",
                table: "MatchResults",
                sql: " \"Outcome\" IN (0, 1, 2, 3, 4) ");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchParticipants_Slot",
                table: "MatchParticipants",
                sql: " \"Slot\" IN (1, 2, 3, 4) ");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchItemUses_Slot",
                table: "MatchItemUses",
                sql: "\"FighterSlot\" IN (1, 2, 3, 4)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchResults_Outcome",
                table: "MatchResults");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchParticipants_Slot",
                table: "MatchParticipants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MatchItemUses_Slot",
                table: "MatchItemUses");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchResults_Outcome",
                table: "MatchResults",
                sql: " \"Outcome\" IN (0, 1, 2) ");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchParticipants_Slot",
                table: "MatchParticipants",
                sql: " \"Slot\" IN (1, 2) ");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MatchItemUses_Slot",
                table: "MatchItemUses",
                sql: "\"FighterSlot\" IN (1, 2)");
        }
    }
}
