using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CharacterSheet.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CharacterSheetDbContext))]
[Migration("20261128225000_AddConstructOperatingEvents")]
public partial class AddConstructOperatingEvents : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "character_construct_operating_events",
            columns: table => new
            {
                CharacterId = table.Column<Guid>(type: "uuid", nullable: false),
                EventId = table.Column<Guid>(type: "uuid", nullable: false),
                OriginRevision = table.Column<long>(type: "bigint", nullable: false),
                OperatingRevision = table.Column<long>(type: "bigint", nullable: false),
                ReviewedCharacterRevision = table.Column<long>(type: "bigint", nullable: false),
                RulesetId = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Fingerprint = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                SourceEvidenceId = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                PresetJson = table.Column<string>(type: "jsonb", nullable: false),
                PlanJson = table.Column<string>(type: "jsonb", nullable: false),
                RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_character_construct_operating_events", x => new { x.CharacterId, x.EventId });
                table.ForeignKey("FK_character_construct_operating_events_character_sheet_roots~",
                    x => x.CharacterId, "character_sheet_roots", "CharacterId", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex(
            name: "IX_character_construct_operating_events_CharacterId_Operating~",
            table: "character_construct_operating_events",
            columns: new[] { "CharacterId", "OperatingRevision" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("character_construct_operating_events");
}
