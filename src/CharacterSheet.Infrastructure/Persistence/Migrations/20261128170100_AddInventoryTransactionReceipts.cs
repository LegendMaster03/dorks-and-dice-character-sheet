using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

/// <summary>
/// Transaction-owned replay receipts; independent of individual inventory
/// occurrences so removing an awarded item does not erase the replay guard.
/// The store accesses this internal table using parameterized SQL.
/// </summary>
[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261128170100_AddInventoryTransactionReceipts")]
public partial class AddInventoryTransactionReceipts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE character_inventory_transaction_receipts (
                "CharacterId" uuid NOT NULL REFERENCES character_sheet_roots ("CharacterId") ON DELETE CASCADE,
                "OperationId" uuid NOT NULL,
                "PayloadHash" varchar(64) NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                PRIMARY KEY ("CharacterId", "OperationId")
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE character_inventory_transaction_receipts;");
}
