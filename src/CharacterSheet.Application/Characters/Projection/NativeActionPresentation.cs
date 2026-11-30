using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Read the current native action projection, never reconstruct a weapon
/// calculation or turn an unresolved feature into a use authorization.</summary>
public static class NativeActionPresentation
{
    public sealed record Result(string Status, IReadOnlyList<ActionAttackPresentationView> Actions);

    public static Result? Read(JsonNode? node,
        IReadOnlyList<CharacterFeaturePresentationView>? classFeatures,
        InventoryMechanicsPresentationView? inventory)
    {
        if (node is not JsonObject projection || Text(projection, "status") != "partial" ||
            projection["actions"] is not JsonArray actions || actions.Count > 4096)
            return null;

        var result = new List<ActionAttackPresentationView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in actions)
        {
            if (entry is not JsonObject action ||
                Text(action, "actionKey") is not { Length: > 0 } key || !seen.Add(key) ||
                Text(action, "displayName") is not { Length: > 0 } name ||
                Text(action, "sourceConceptKey") is not { Length: > 0 } source ||
                Text(action, "kind") is not ("attack" or "activity") ||
                Text(action, "state") != "partial" ||
                Text(action, "unresolvedReason") is not { Length: > 0 } reason ||
                action["limitedUse"] is not JsonValue limitedValue ||
                !limitedValue.TryGetValue<bool>(out var limited))
                return null;
            var occurrence = Text(action, "sourceOccurrenceId");
            string sourceLabel;
            if (occurrence is not null)
            {
                // Preserve the occurrence boundary. An item definition alone
                // is not proof of ownership or effective equipped state.
                if (!Guid.TryParseExact(occurrence, "D", out var id) || key != "weapon:" + occurrence ||
                    Text(action, "kind") != "attack" || limited ||
                    inventory?.Snapshot?.Any(item => item.Id == id &&
                        item.RuleConceptKey == source && item.IsEquipped &&
                        item.IsCarried && item.Quantity == 1 && item.ContainerOccurrenceId is null) != true ||
                    inventory.ItemOccurrences?.Any(item => item.OccurrenceId == id &&
                        item.Facts?.Any(fact => fact.Key == "equipment-category" && fact.Value == "weapon") == true) != true)
                    return null;
                sourceLabel = "Native equipped weapon";
            }
            else
            {
                if (key != "feature:" + source ||
                    classFeatures?.Any(feature => feature.Key == source && feature.Label == name &&
                        feature.State == "established") != true)
                    return null;
                sourceLabel = "Native Class feature";
            }
            result.Add(new(key, name, ActionType: Text(action, "actionType"),
                SourceAttributions: [new("native-action:" + key, sourceLabel, Detail: source)],
                ActionKind: Text(action, "kind"), ActionStatus: "partial", LimitedUse: limited,
                Description: Text(action, "description"), UnresolvedReason: reason,
                SourceOccurrenceId: occurrence));
        }
        return new("partial", result.ToArray());
    }

    private static string? Text(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
