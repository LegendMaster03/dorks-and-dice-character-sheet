using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261202223000_AddMagicLifecycleState")]
public partial class AddMagicLifecycleState : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE TABLE character_magic_lifecycle (
                "CharacterId" uuid PRIMARY KEY REFERENCES character_sheet_roots ("CharacterId") ON DELETE CASCADE,
                "Snapshot" text NOT NULL CHECK (octet_length("Snapshot") <= 4194304)
            );
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE character_magic_lifecycle;");
}
