using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261202222000_AddMagicCastEvidence")]
public partial class AddMagicCastEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            ALTER TABLE character_verified_state_events ADD COLUMN "MagicCast" text NULL;
            CREATE INDEX character_verified_magic_cast_identity
            ON character_verified_state_events ("CharacterId", (("MagicCast"::jsonb -> 'event' -> 'context' -> 'identity' ->> 'eventId') COLLATE "C"))
            WHERE "MagicCast" IS NOT NULL;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DROP INDEX character_verified_magic_cast_identity;
            ALTER TABLE character_verified_state_events DROP COLUMN "MagicCast";
            """);
}
