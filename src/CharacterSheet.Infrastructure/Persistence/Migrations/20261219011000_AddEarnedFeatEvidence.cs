using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261219011000_AddEarnedFeatEvidence")]
public partial class AddEarnedFeatEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            ALTER TABLE character_verified_state_events ADD COLUMN "EarnedFeat" text NULL;
            CREATE UNIQUE INDEX ux_character_earned_feat_opportunity
            ON character_verified_state_events ("CharacterId", (("EarnedFeat"::jsonb)->>'opportunityId'))
            WHERE "EarnedFeat" IS NOT NULL;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DROP INDEX ux_character_earned_feat_opportunity;
            ALTER TABLE character_verified_state_events DROP COLUMN "EarnedFeat";
            """);
}
