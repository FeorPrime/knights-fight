using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace KnightFight.Api.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Challengers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ChallengerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Secret = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Challenges = table.Column<int>(type: "integer", nullable: false),
                    Wins = table.Column<int>(type: "integer", nullable: false),
                    Loses = table.Column<int>(type: "integer", nullable: false),
                    Draws = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AvatarBlob = table.Column<byte[]>(type: "bytea", nullable: true),
                    DefaultAvatarIndex = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Challengers", x => x.Id);
                    table.CheckConstraint("CK_Challengers_Avatar_SingleSource", "(\"AvatarBlob\" IS NOT NULL AND \"DefaultAvatarIndex\" IS NULL) OR (\"AvatarBlob\" IS NULL AND \"DefaultAvatarIndex\" IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "StoredMatchTurns",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    TurnNumber = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FrameJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredMatchTurns", x => new { x.MatchId, x.TurnNumber });
                });

            migrationBuilder.CreateTable(
                name: "Matches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Lifecycle = table.Column<string>(type: "text", nullable: false),
                    LatestTurnNumber = table.Column<int>(type: "integer", nullable: true),
                    InitialSnapshotJson = table.Column<string>(type: "jsonb", nullable: true),
                    IsUnranked = table.Column<bool>(type: "boolean", nullable: false),
                    AdditionalLadder = table.Column<string>(type: "text", nullable: true)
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
                    table.CheckConstraint("CK_MatchParticipants_Slot", " \"Slot\" IN (1, 2, 3, 4) ");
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
                    table.CheckConstraint("CK_MatchResults_Outcome", " \"Outcome\" IN (0, 1, 2, 3, 4) ");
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

            migrationBuilder.CreateTable(
                name: "MatchItemUses",
                columns: table => new
                {
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    FighterSlot = table.Column<int>(type: "integer", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    ItemName = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchItemUses", x => new { x.MatchId, x.FighterSlot, x.Category, x.ItemName });
                    table.CheckConstraint("CK_MatchItemUses_Category", "\"Category\" IN ('Weapon', 'Offhand', 'Bonus')");
                    table.CheckConstraint("CK_MatchItemUses_Slot", "\"FighterSlot\" IN (1, 2, 3, 4)");
                    table.ForeignKey(
                        name: "FK_MatchItemUses_MatchParticipants_MatchId_FighterSlot",
                        columns: x => new { x.MatchId, x.FighterSlot },
                        principalTable: "MatchParticipants",
                        principalColumns: new[] { "MatchId", "Slot" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MatchItemUses_Category_ItemName",
                table: "MatchItemUses",
                columns: new[] { "Category", "ItemName" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MatchItemUses");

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

            migrationBuilder.DropTable(
                name: "StoredMatchTurns");

            migrationBuilder.DropTable(
                name: "Challengers");
        }
    }
}
