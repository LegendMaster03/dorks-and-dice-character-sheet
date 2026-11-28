using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261128224000_AddLifeExperienceGrantReceipt")]
public sealed class AddLifeExperienceGrantReceipt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(
            name: "LifeExperienceGrantReceiptJson", table: "character_sheet_roots",
            type: "jsonb", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "LifeExperienceGrantReceiptJson", table: "character_sheet_roots");
}
