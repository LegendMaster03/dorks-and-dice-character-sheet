using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261202224000_AddEarnedClassLevelEvidence")]
public partial class AddEarnedClassLevelEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            ALTER TABLE character_verified_state_events ADD COLUMN "EarnedClassLevel" text NULL;
            """);
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            ALTER TABLE character_verified_state_events DROP COLUMN "EarnedClassLevel";
            """);
}
