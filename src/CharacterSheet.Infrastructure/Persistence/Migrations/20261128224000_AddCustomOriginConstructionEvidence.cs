using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261128224000_AddCustomOriginConstructionEvidence")]
public partial class AddCustomOriginConstructionEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Old rich sheets remain unclassified, not automatically reopened.
        migrationBuilder.AddColumn<bool>("CreationCandidate", "character_sheet_roots",
            type: "boolean", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<string>("ConstructionEvidenceJson", "character_authorized_origins",
            type: "jsonb", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("ConstructionEvidenceJson", "character_authorized_origins");
        migrationBuilder.DropColumn("CreationCandidate", "character_sheet_roots");
    }
}
