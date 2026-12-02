using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

/// <summary>Server-verified mechanics events, committed with their character
/// state changes. No EF entity or second health balance store.</summary>
[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261202220000_AddVerifiedStateEvents")]
public partial class AddVerifiedStateEvents : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE character_verified_state_events (
                "CharacterId" uuid NOT NULL REFERENCES character_sheet_roots ("CharacterId") ON DELETE CASCADE,
                "EventId" varchar(160) COLLATE "C" NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                PRIMARY KEY ("CharacterId", "EventId")
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE character_verified_state_events;");
}
