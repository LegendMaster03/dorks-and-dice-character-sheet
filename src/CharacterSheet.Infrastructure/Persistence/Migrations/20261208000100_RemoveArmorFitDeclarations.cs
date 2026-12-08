using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261208000100_RemoveArmorFitDeclarations")]
public partial class RemoveArmorFitDeclarations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("ArmorFits", "character_inventory_item_occurrences");
        migrationBuilder.DropColumn("ArmorOrdinaryUnmodified", "character_inventory_item_occurrences");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("ArmorFits", "character_inventory_item_occurrences", type: "boolean", nullable: true);
        migrationBuilder.AddColumn<bool>("ArmorOrdinaryUnmodified", "character_inventory_item_occurrences", type: "boolean", nullable: true);
    }
}
