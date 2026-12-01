using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnightFight.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMatchItemUses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
                    table.CheckConstraint("CK_MatchItemUses_Slot", "\"FighterSlot\" IN (1, 2)");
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
        }
    }
}
