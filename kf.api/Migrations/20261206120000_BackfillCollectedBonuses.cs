using KnightFight.Api.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace KnightFight.Api.Migrations;

[DbContext(typeof(KfContext))]
[Migration("20261206120000_BackfillCollectedBonuses")]
public partial class BackfillCollectedBonuses : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO "MatchItemUses" ("MatchId", "FighterSlot", "Category", "ItemName")
            SELECT turn."MatchId", participant."Slot", 'Bonus', bonus.value->>'type'
            FROM "MatchResults" AS result
            JOIN "MatchTurns" AS turn ON turn."MatchId" = result."MatchId"
                AND turn."TurnNumber" <= result."TerminalTurnNumber" AND turn."PayloadVersion" = 1
            CROSS JOIN LATERAL jsonb_array_elements(turn."PayloadJson"->'events') AS pickup(value)
            JOIN "MatchParticipants" AS participant ON participant."MatchId" = turn."MatchId"
                AND participant."FighterId" = pickup.value->>'subjectId'
            CROSS JOIN LATERAL jsonb_array_elements(turn."PayloadJson"->'state'->'bonuses') AS bonus(value)
            WHERE pickup.value->>'eventType' = 'BonusCollected'
                AND bonus.value->'isCollected' = 'true'::jsonb
                AND bonus.value->'position' = pickup.value->'position'
                AND pickup.value->>'description' = concat(participant."DisplayName", ' picked up ', bonus.value->>'type')
                AND bonus.value->>'type' IS NOT NULL
            ON CONFLICT ("MatchId", "FighterSlot", "Category", "ItemName") DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The recovered facts remain valid after rolling back the application.
    }
}
