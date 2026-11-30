using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnightFight.Api.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeMatchPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Matches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Lifecycle = table.Column<string>(type: "text", nullable: false),
                    LatestTurnNumber = table.Column<int>(type: "integer", nullable: true),
                    InitialSnapshotJson = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Matches", x => x.Id);
                    table.CheckConstraint("CK_Matches_Lifecycle", " \"Lifecycle\" IN ('Active', 'Finished', 'Interrupted') ");
                });

            migrationBuilder.CreateTable(
                name: "MatchParticipants",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false),
                    FighterId = table.Column<string>(type: "text", nullable: false),
                    DisplayName = table.Column<string>(type: "text", nullable: false),
                    ChallengerId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchParticipants", x => new { x.MatchId, x.Slot });
                    table.CheckConstraint("CK_MatchParticipants_Slot", " \"Slot\" IN (1, 2) ");
                    table.ForeignKey(
                        name: "FK_MatchParticipants_Challengers_ChallengerId",
                        column: x => x.ChallengerId,
                        principalTable: "Challengers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_MatchParticipants_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MatchTurns",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    TurnNumber = table.Column<int>(type: "integer", nullable: false),
                    PayloadVersion = table.Column<int>(type: "integer", nullable: false),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchTurns", x => new { x.MatchId, x.TurnNumber });
                    table.CheckConstraint("CK_MatchTurns_Number", " \"TurnNumber\" >= 0 ");
                    table.CheckConstraint("CK_MatchTurns_Version", " \"PayloadVersion\" > 0 ");
                    table.ForeignKey(
                        name: "FK_MatchTurns_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MatchResults",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    TerminalTurnNumber = table.Column<int>(type: "integer", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    Fighter1CreditedId = table.Column<long>(type: "bigint", nullable: true),
                    Fighter2CreditedId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchResults", x => x.MatchId);
                    table.CheckConstraint("CK_MatchResults_Credit", "(\"Fighter1CreditedId\" IS NULL AND \"Fighter2CreditedId\" IS NULL)\nOR (\"Fighter1CreditedId\" IS NOT NULL AND \"Fighter2CreditedId\" IS NOT NULL\n    AND \"Fighter1CreditedId\" <> \"Fighter2CreditedId\")");
                    table.CheckConstraint("CK_MatchResults_Outcome", " \"Outcome\" IN (0, 1, 2) ");
                    table.ForeignKey(
                        name: "FK_MatchResults_MatchTurns_MatchId_TerminalTurnNumber",
                        columns: x => new { x.MatchId, x.TerminalTurnNumber },
                        principalTable: "MatchTurns",
                        principalColumns: new[] { "MatchId", "TurnNumber" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_Id_LatestTurnNumber",
                table: "Matches",
                columns: new[] { "Id", "LatestTurnNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_Matches_StartedAt_Id",
                table: "Matches",
                columns: new[] { "StartedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_MatchParticipants_ChallengerId",
                table: "MatchParticipants",
                column: "ChallengerId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchResults_MatchId_TerminalTurnNumber",
                table: "MatchResults",
                columns: new[] { "MatchId", "TerminalTurnNumber" });

            migrationBuilder.AddForeignKey(
                name: "FK_Matches_MatchTurns_Id_LatestTurnNumber",
                table: "Matches",
                columns: new[] { "Id", "LatestTurnNumber" },
                principalTable: "MatchTurns",
                principalColumns: new[] { "MatchId", "TurnNumber" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Matches_MatchTurns_Id_LatestTurnNumber",
                table: "Matches");

            migrationBuilder.DropTable(
                name: "MatchParticipants");

            migrationBuilder.DropTable(
                name: "MatchResults");

            migrationBuilder.DropTable(
                name: "MatchTurns");

            migrationBuilder.DropTable(
                name: "Matches");
        }
    }
}
