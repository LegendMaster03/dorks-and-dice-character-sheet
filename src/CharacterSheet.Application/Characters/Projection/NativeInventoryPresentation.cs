using System.Globalization;
using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Translates the read-only native inventory result into presentation
/// facts. No equipment or weight arithmetic is performed by the Sheet.</summary>
public static class NativeInventoryPresentation
{
    public sealed record Input(string OccurrenceId, string? DefinitionId,
        int Quantity, bool IsCarried, bool IsEquipped, bool IsAttuned,
        string? ContainerOccurrenceId, int? ArmorManufacturedSizeIndex = null);

    public static Input[] CreateInput(IReadOnlyList<CharacterInventoryItemOccurrenceView> items) =>
        items.Select(item => new Input(item.Id.ToString("D"), item.RuleConceptKey,
            item.Quantity, item.IsCarried, item.IsEquipped, item.IsAttuned,
            item.ContainerOccurrenceId?.ToString("D"), item.ArmorManufacturedSizeIndex)).ToArray();

    public sealed record ArmorPreviewInput(string? HoldingId = null,
        int? ManufacturedSizeIndex = null, int? WearerSizeIndex = null);

    // Core derives the actual worn armor from inventory and uses its
    // authored default size when no instance override has been saved.
    public static ArmorPreviewInput CreateArmorPreview(
        IReadOnlyList<CharacterInventoryItemOccurrenceView> items, string? verifiedWearerSize)
    {
        var declared = items.Where(i => i.IsEquipped && i.ArmorManufacturedSizeIndex is not null).ToArray();
        if (declared.Length != 1) return new(WearerSizeIndex: ReadSizeIndex(verifiedWearerSize));
        var armor = declared[0];
        return new(armor.Id.ToString("D"), armor.ArmorManufacturedSizeIndex,
            ReadSizeIndex(verifiedWearerSize));
    }

    public sealed record ShieldPreviewInput(string? HoldingId = null, bool? UsableOrdinaryUnmodified = null);

    public static ShieldPreviewInput CreateShieldPreview(IReadOnlyList<CharacterInventoryItemOccurrenceView> items)
    {
        var declared = items.Where(i => i.IsEquipped && i.ShieldUsableOrdinaryUnmodified is not null).ToArray();
        return declared.Length == 1
            ? new(declared[0].Id.ToString("D"), declared[0].ShieldUsableOrdinaryUnmodified)
            : new();
    }

    public const string EncumbranceOptionKey = "native-encumbrance.enabled";

    public sealed record EncumbranceInput(bool Enabled, int? EffectiveCapacitySizeIndex);

    public static EncumbranceInput CreateEncumbranceInput(bool enabled, string? verifiedCapacitySize) =>
        new(enabled, ReadSizeIndex(verifiedCapacitySize));

    private static int? ReadSizeIndex(string? size)
    {
        if (size is null) return null;
        var normalized = size.StartsWith("size.", StringComparison.Ordinal) ? size[5..] : size;
        string[] named = ["fine", "diminutive", "tiny", "small", "medium", "large", "huge", "gargantuan", "colossal"];
        int index = Array.IndexOf(named, normalized);
        if (index >= 0) return index - 4;
        if (normalized.StartsWith("index.", StringComparison.Ordinal) &&
            int.TryParse(normalized.AsSpan(6), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int actual) &&
            normalized == "index." + actual.ToString(CultureInfo.InvariantCulture)) return actual;
        return null;
    }

    public static InventoryMechanicsPresentationView? Read(JsonNode? node,
        IReadOnlyList<CharacterInventoryItemOccurrenceView> saved, JsonNode? armorPreview = null,
        JsonNode? shieldPreview = null, JsonNode? encumbrance = null, bool encumbranceEnabled = false)
    {
        if (node is not JsonObject projection || Text(projection, "status") is not ("resolved" or "partial") ||
            projection["items"] is not JsonArray items || items.Count != saved.Count)
            return null;
        var byId = saved.ToDictionary(item => item.Id);
        var seen = new HashSet<Guid>();
        var views = new List<ItemOccurrenceMechanicsPresentationView>();
        foreach (var entry in items)
        {
            if (entry is not JsonObject item || !Guid.TryParseExact(Text(item, "occurrenceId"), "D", out var id) ||
                !seen.Add(id) || !byId.TryGetValue(id, out var occurrence) ||
                Text(item, "definitionId") != occurrence.RuleConceptKey ||
                Text(item, "status") is not ("resolved" or "partial"))
                return null;

            var facts = new List<DisplayFieldPresentationView>();
            if (Decimal(item, "unitWeightPounds") is decimal pounds)
                facts.Add(new("weight", "Weight per unit", Weight(pounds)));
            else if (Decimal(item, "armorReferenceWeightPounds") is decimal referencePounds)
                facts.Add(new("armor-reference-weight", "Medium armor reference weight", Weight(referencePounds)));
            if (Text(item, "equipmentTypeId") is { Length: > 0 } type &&
                Text(item, "equipmentCategory") is "weapon" or "armor" or "shield" or "tool")
            {
                facts.Add(new("equipment-category", "Equipment category", Text(item, "equipmentCategory")!));
                facts.Add(new("equipment-type", "Equipment type", type));
            }
            // Classification is a physical inventory fact. Only the separate
            // equipment type link above represents the qualification taxonomy.
            if (!facts.Any(fact => fact.Key == "equipment-category") &&
                Text(item, "inventoryCategory") is "weapon" or "armor" or "shield" or "tool" or
                    "ammunition" or "focus" or "gear" or "trade-good" or "food" or "tack" or
                    "harvest-component" or "essence" or "material")
                facts.Add(new("item-type", "Item category", Text(item, "inventoryCategory")!));
            if (item["requiresAttunement"] is JsonValue attunement && attunement.TryGetValue<bool>(out var required))
                facts.Add(new("requires-attunement", "Requires attunement", required ? "Yes" : "No"));
            if (Text(item, "inventoryCategory") == "armor" &&
                item["armorManufacturedSizeIndex"] is JsonValue size && size.TryGetValue<int>(out var manufacturedSize))
                facts.Add(new("armor-manufactured-size-index", "Manufactured size index", manufacturedSize.ToString(CultureInfo.InvariantCulture)));
            if (Text(item, "inventoryCategory") == "armor" && item["armorHandlingReference"] is JsonObject handling)
            {
                AddDuration("donning", "armor-donning", "Donning (reference)");
                AddDuration("assistedDonning", "armor-assisted-donning", "Assisted donning (reference)");
                AddDuration("removal", "armor-removal", "Removal (reference)");
                AddDuration("assistedRemoval", "armor-assisted-removal", "Assisted removal (reference)");

                void AddDuration(string property, string key, string label)
                {
                    if (handling[property] is not JsonObject duration ||
                        duration["value"] is not JsonValue number || !number.TryGetValue<int>(out var value) ||
                        value <= 0 || Text(duration, "unit") is not ("minute" or "second" or "action"))
                        return;
                    var unit = Text(duration, "unit")!;
                    facts.Add(new(key, label, value.ToString(CultureInfo.InvariantCulture) + " " + unit +
                        (value == 1 ? "" : "s")));
                }
            }
            if (occurrence.IsEquipped && Text(item, "inventoryCategory") == "armor" &&
                armorPreview is JsonObject armor)
            {
                var armorStatus = Text(armor, "status");
                if (Text(armor, "holdingId") == occurrence.Id.ToString("D") &&
                    armorStatus is "resolved" or "training-unresolved")
                {
                    AddArmorFact("protectionContribution", "armor-protection", "Physical protection");
                    AddArmorFact("avoidanceContribution", "armor-avoidance", "Avoidance");
                    AddArmorFact("armorCheckPenalty", "armor-check-penalty", "Armor Check Penalty");
                    AddArmorFact("speedAdjustmentFeet", "armor-speed-adjustment", "Speed adjustment", " ft");
                    AddArmorFact("attackRollAdjustment", "armor-attack-adjustment", "Untrained attack adjustment");
                    if (armor["affectedSkillDisadvantage"] is JsonValue disadvantage &&
                        disadvantage.TryGetValue<bool>(out var applies) && applies)
                        facts.Add(new("armor-skill-roll-restriction", "Affected physical Skill checks", "Disadvantage"));
                    facts.Add(new("armor-fit-status", "Armor projection", armorStatus == "resolved"
                        ? "Compatible size; resolved training" : "Compatible size; training unresolved"));
                }
                else if (armorStatus == "unresolved")
                    facts.Add(new("armor-fit-status", "Armor projection",
                        Text(armor, "reason") ?? "Review the equipped armor and manufactured size."));

                void AddArmorFact(string property, string key, string label, string suffix = "")
                {
                    if (armor[property] is JsonValue number && number.TryGetValue<int>(out int value))
                        facts.Add(new(key, label, (value > 0 ? "+" : "") +
                            value.ToString(CultureInfo.InvariantCulture) + suffix));
                }
            }
            if (occurrence.IsEquipped && Text(item, "inventoryCategory") == "shield" &&
                shieldPreview is JsonObject shield)
            {
                if (Text(shield, "status") == "resolved" &&
                    Text(shield, "holdingId") == occurrence.Id.ToString("D"))
                {
                    if (shield["shieldContribution"] is JsonValue ac && ac.TryGetValue<int>(out var bonus))
                        facts.Add(new("shield-contribution", "Shield contribution", (bonus > 0 ? "+" : "") + bonus.ToString(CultureInfo.InvariantCulture)));
                    if (shield["speedAdjustmentFeet"] is JsonValue speed && speed.TryGetValue<int>(out var feet))
                        facts.Add(new("shield-speed-adjustment", "Speed adjustment", feet.ToString(CultureInfo.InvariantCulture) + " ft"));
                    facts.Add(new("shield-state-status", "Shield projection", "Declared ordinary usable shield"));
                }
                else if (Text(shield, "status") == "unresolved")
                    facts.Add(new("shield-state-status", "Shield projection",
                        Text(shield, "reason") ?? "Review the equipped shield declaration."));
            }
            if (Text(item, "status") == "partial")
                facts.Add(new("item-mechanics-status", "Item facts", "Partially resolved"));
            var attribution = occurrence.RuleConceptKey is not null &&
                facts.Any(fact => fact.Key is "weight" or "equipment-category" or "item-type" or "requires-attunement")
                ? new SourceAttributionPresentationView[] {
                    new("native-item:" + occurrence.RuleConceptKey, "Native item definition",
                        Detail: occurrence.RuleConceptKey) } : null;
            // Only Core can derive group coverage. Do not interpret equipment
            // taxonomy or infer nonproficiency from an absent source.
            if (facts.Any(fact => fact.Key == "equipment-type") &&
                item["equipmentCoverage"] is JsonObject coverage &&
                Text(coverage, "scope") is "composed" or "earned-class-features" or "known-sources" &&
                coverage["provenance"] is JsonArray provenance &&
                ReadCoverage(coverage, provenance, Text(item, "equipmentCategory")!) is { } verified)
            {
                facts.Add(new("equipment-proficiency", "Equipment proficiency",
                    verified.Proficient switch { true => "Proficient", false => "Not proficient", _ => "Unresolved" }));
                if (verified.Sources.Length > 0)
                    attribution = (attribution ?? []).Concat(verified.Sources).ToArray();
            }
            views.Add(new(id, Facts: facts, SourceAttributions: attribution));
        }
        var total = Decimal(projection, "carriedWeightPounds");
        return new(views,
            ReadCarrying(total, encumbrance, encumbranceEnabled),
            saved.Select(item => new InventoryOccurrenceSnapshotView(item.Id, item.RuleConceptKey,
                item.Quantity, item.IsCarried, item.IsEquipped, item.IsAttuned,
                item.ContainerOccurrenceId, item.ArmorManufacturedSizeIndex, item.ShieldUsableOrdinaryUnmodified)).ToArray());
    }

    private static InventoryCarryingPresentationView ReadCarrying(decimal? total, JsonNode? node, bool enabled)
    {
        var status = node is JsonObject assessment ? Text(assessment, "status") : null;
        // Never use an assessment from the opposite option state.
        if (enabled && status is not ("unencumbered" or "encumbered" or "heavily-encumbered" or
                "assistance-required" or "unresolved" or "invalid-input") ||
            !enabled && status != "disabled")
            status = "unavailable";
        var result = status != "unavailable" ? node as JsonObject : null;
        decimal? capacity = result is null ? null : Decimal(result, "carryCapacityPounds");
        int? speed = result?["speedReductionFeet"] is JsonValue speedValue &&
            speedValue.TryGetValue<int>(out var amount) && amount >= 0 ? amount : null;
        var disadvantaged = result?["disadvantagedAbilityIds"] is JsonArray abilities
            ? abilities.OfType<JsonValue>().Select(x => x.TryGetValue<string>(out var id) ? id : null)
                .Where(x => x is not null).Select(x => x!).Distinct(StringComparer.Ordinal).ToArray()
            : Array.Empty<string>();
        // Validate the assessment's shape, without reimplementing its thresholds.
        if (enabled && status is ("unencumbered" or "encumbered" or "heavily-encumbered") &&
            (total is null || capacity is null || speed is null ||
             status == "heavily-encumbered" && disadvantaged.Length == 0))
            status = "unresolved";
        if (!enabled || status != "heavily-encumbered") disadvantaged = [];
        if (status is "unresolved" or "invalid-input" or "unavailable" or "assistance-required") speed = null;
        var label = !enabled ? "Encumbrance disabled" : status switch
        {
            "unencumbered" => "Unencumbered",
            "encumbered" => "Encumbered",
            "heavily-encumbered" => "Heavily encumbered",
            "assistance-required" => "Above carrying capacity — assistance required",
            _ => "Load not resolved"
        };
        return new(new("carried-weight", "Weight carried", total is decimal value ? Weight(value) : "Unavailable"),
            new("load", "Load", label),
            capacity is decimal pounds ? new("carrying-capacity", "Carrying capacity", Weight(pounds)) : null,
            enabled, status, speed, disadvantaged);
    }

    private sealed record Coverage(bool? Proficient, SourceAttributionPresentationView[] Sources);

    private static Coverage? ReadCoverage(JsonObject coverage, JsonArray provenance, string category)
    {
        var scope = Text(coverage, "scope");
        var status = Text(coverage, "status");
        if (provenance.Count > 1500) return null;
        if (status == "unresolved" && coverage["proficient"] is null && provenance.Count == 0)
            return new(null, []);
        if (status != "resolved" || coverage["proficient"] is not JsonValue value ||
            !value.TryGetValue<bool>(out var proficient) ||
            scope != "composed" && (!proficient || category == "tool") ||
            proficient != (provenance.Count > 0)) return null;
        var sources = new List<SourceAttributionPresentationView>();
        var seen = new HashSet<(string, string, string)>();
        foreach (var row in provenance)
        {
            if (row is not JsonObject source ||
                Text(source, "sourceId") is not { Length: > 0 and <= 160 } sourceId ||
                Text(source, "sourceOccurrenceId") is not { Length: > 0 and <= 160 } occurrence ||
                Text(source, "grantId") is not { Length: > 0 and <= 160 } grant ||
                !seen.Add((sourceId, occurrence, grant))) return null;
            sources.Add(new("equipment-grant:" + occurrence + ":" + grant, sourceId,
                Detail: "Equipment proficiency · " + grant, PresentationRequired: true));
        }
        return new(proficient, sources.ToArray());
    }

    private static string? Text(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    private static decimal? Decimal(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<decimal>(out var number) && number >= 0
            ? number : null;
    private static string Weight(decimal value) => value.ToString("0.############################",
        CultureInfo.InvariantCulture) + " lb";
}
