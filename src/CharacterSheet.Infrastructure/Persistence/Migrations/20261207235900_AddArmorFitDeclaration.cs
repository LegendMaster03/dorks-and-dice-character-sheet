using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261207235900_AddArmorFitDeclaration")]
public partial class AddArmorFitDeclaration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("ArmorManufacturedSizeIndex",
            "character_inventory_item_occurrences", type: "integer", nullable: true);
        migrationBuilder.AddColumn<bool>("ArmorFits",
            "character_inventory_item_occurrences", type: "boolean", nullable: true);
        migrationBuilder.AddColumn<bool>("ArmorOrdinaryUnmodified",
            "character_inventory_item_occurrences", type: "boolean", nullable: true);
        migrationBuilder.AddColumn<bool>("ShieldUsableOrdinaryUnmodified",
            "character_inventory_item_occurrences", type: "boolean", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var column in new[] { "ArmorManufacturedSizeIndex", "ArmorFits", "ArmorOrdinaryUnmodified", "ShieldUsableOrdinaryUnmodified" })
            migrationBuilder.DropColumn(column, "character_inventory_item_occurrences");
    }
}
