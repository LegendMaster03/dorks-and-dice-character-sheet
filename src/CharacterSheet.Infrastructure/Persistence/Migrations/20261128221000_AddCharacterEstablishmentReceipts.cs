using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261128221000_AddCharacterEstablishmentReceipts")]
public partial class AddCharacterEstablishmentReceipts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // No historical row is inferred to be a new or established build.
        // Existing authorized Origin records retain their original semantics.
        migrationBuilder.CreateTable(
            name: "character_establishment_receipts",
            columns: table => new
            {
                CharacterId = table.Column<Guid>(type: "uuid", nullable: false),
                RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                RequestJson = table.Column<string>(type: "jsonb", nullable: false),
                CommittedOriginRevision = table.Column<long>(type: "bigint", nullable: false),
                CommittedCharacterRevision = table.Column<long>(type: "bigint", nullable: false),
                DeferredContentJson = table.Column<string>(type: "jsonb", nullable: false),
                ParticipantEvidenceJson = table.Column<string>(type: "jsonb", nullable: false),
                RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_character_establishment_receipts", x => x.CharacterId);
                table.ForeignKey("FK_character_establishment_receipts_character_sheet_roots_Char~",
                    x => x.CharacterId, "character_sheet_roots", "CharacterId", onDelete: ReferentialAction.Cascade);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "character_establishment_receipts");
}
