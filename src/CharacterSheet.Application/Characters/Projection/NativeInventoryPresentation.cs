using System.Globalization;
using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Translates the read-only native inventory result into presentation
/// facts. No equipment or weight arithmetic is performed by the Sheet.</summary>
public static class NativeInventoryPresentation
{
    public sealed record Input(string OccurrenceId, string? DefinitionId,
        int Quantity, bool IsCarried, bool IsEquipped, bool IsAttuned,
        string? ContainerOccurrenceId);

    public static Input[] CreateInput(IReadOnlyList<CharacterInventoryItemOccurrenceView> items) =>
        items.Select(item => new Input(item.Id.ToString("D"), item.RuleConceptKey,
            item.Quantity, item.IsCarried, item.IsEquipped, item.IsAttuned,
            item.ContainerOccurrenceId?.ToString("D"))).ToArray();

    public static InventoryMechanicsPresentationView? Read(JsonNode? node,
        IReadOnlyList<CharacterInventoryItemOccurrenceView> saved)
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
            if (Text(item, "status") == "partial")
                facts.Add(new("item-mechanics-status", "Item facts", "Partially resolved"));
            var attribution = occurrence.RuleConceptKey is not null &&
                facts.Any(fact => fact.Key is "weight" or "equipment-category" or "item-type" or "requires-attunement")
                ? new SourceAttributionPresentationView[] {
                    new("native-item:" + occurrence.RuleConceptKey, "Native item definition",
                        Detail: occurrence.RuleConceptKey) } : null;
            views.Add(new(id, Facts: facts, SourceAttributions: attribution));
        }
        var total = Decimal(projection, "carriedWeightPounds");
        return new(views,
            new(new("carried-weight", "Weight carried", total is decimal value ? Weight(value) : "Unavailable"),
                new("load", "Load", "Load not resolved")),
            saved.Select(item => new InventoryOccurrenceSnapshotView(item.Id, item.RuleConceptKey,
                item.Quantity, item.IsCarried, item.IsEquipped, item.IsAttuned,
                item.ContainerOccurrenceId)).ToArray());
    }

    private static string? Text(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    private static decimal? Decimal(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<decimal>(out var number) && number >= 0
            ? number : null;
    private static string Weight(decimal value) => value.ToString("0.############################",
        CultureInfo.InvariantCulture) + " lb";
}
