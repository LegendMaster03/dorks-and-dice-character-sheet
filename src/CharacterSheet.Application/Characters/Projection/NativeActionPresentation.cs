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
            projection["actions"] is not JsonArray actions ||
            actions.Count > 4096 + 33 * (classFeatures?.Count ?? 0))
            return null;

        // The native inventory is bounded independently of feature grants.
        // Index validated snapshots once instead of scanning for every row.
        var owned = inventory?.Snapshot?.ToLookup(item => item.Id);
        var factsByOccurrence = inventory?.ItemOccurrences?.ToLookup(item => item.OccurrenceId);
        var grants = classFeatures?.ToLookup(feature => feature.Key, StringComparer.Ordinal);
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
                if (!Guid.TryParseExact(occurrence, "D", out var id) ||
                    occurrence != id.ToString("D") || key != "weapon:" + occurrence ||
                    Text(action, "kind") != "attack" || limited || owned is null || factsByOccurrence is null)
                    return null;
                var snapshots = owned[id].ToArray();
                var occurrences = factsByOccurrence[id].ToArray();
                if (snapshots.Length != 1 || occurrences.Length != 1)
                    return null;
                var item = snapshots[0];
                var facts = occurrences[0].Facts;
                if (item.RuleConceptKey != source || !item.IsEquipped || !item.IsCarried ||
                    item.Quantity != 1 || item.ContainerOccurrenceId is not null ||
                    facts?.Any(fact => fact.Key == "equipment-category" && fact.Value == "weapon") != true ||
                    facts.Any(fact => fact.Key == "requires-attunement" &&
                        fact.Value == (item.IsAttuned ? "Yes" : "No")) != true)
                    return null;
                sourceLabel = "Native equipped weapon";
            }
            else
            {
                var featureKey = "feature:" + source;
                var single = key == featureKey;
                var multi = key.StartsWith(featureKey + ":", StringComparison.Ordinal) &&
                    key.Length - featureKey.Length is >= 2 and <= 101 &&
                    key[(featureKey.Length + 1)..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.');
                if ((!single && !multi) || grants?[source].Any(feature =>
                    feature.State == "established" &&
                    feature.Kind is ("classFeature" or "subclassFeature" or "artistic-expression" or "artistic-technique") &&
                    (!single || feature.Label == name)) != true)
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
