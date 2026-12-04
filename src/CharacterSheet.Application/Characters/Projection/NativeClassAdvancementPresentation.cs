using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Presentation-only summary of the final Core projection. A newly
/// acquired grant is not itself a committed inventory, spell or resource change.</summary>
public static class NativeClassAdvancementPresentation
{
    public static IReadOnlyList<CharacterAdvancementChangeView> ReadChanges(JsonNode projection,
        string classId, string occurrenceId, int level)
    {
        var changes = new List<CharacterAdvancementChangeView>();
        // Scope the same ancestry validation to the target class. The projection
        // can contain other classes' grants; they are not new target benefits.
        var earned = NativeCharacterPresentationBridge.ReadGrantedFeatures(projection,
            [(classId, occurrenceId, level)]) ?? [];
        var acquired = earned.Where(f => f.SourceConceptKey == classId &&
            f.AcquisitionLevel == level &&
            (f.ClassOccurrenceId is null || f.ClassOccurrenceId == occurrenceId))
            .ToDictionary(f => f.Key, StringComparer.Ordinal);
        foreach (var feature in acquired.Values)
            changes.Add(new("resulting-feature", feature.Label));
        if (projection["earnedClassEquipment"] is JsonObject equipment &&
            Text(equipment, "status") is "resolved" or "partial" &&
            Text(equipment, "rulesetId") == Text(projection, "rulesetId") &&
            Text(equipment, "fingerprint") == Text(projection, "fingerprint") &&
            equipment["qualifications"] is JsonArray qualifications)
        {
            var seen = new HashSet<(string, string)>();
            foreach (var qualification in qualifications)
                if (Text(qualification, "qualificationId") is { Length: > 0 } target &&
                    qualification?["provenance"] is JsonArray provenance)
                    foreach (var source in provenance)
                        if (Text(source, "sourceId") is { } id && acquired.TryGetValue(id, out var feature) &&
                            feature.ClassOccurrenceId == occurrenceId &&
                            Text(source, "sourceOccurrenceId") == occurrenceId + ":" + id + ":" + level &&
                            seen.Add((id, target)))
                            changes.Add(new("resulting-equipment-proficiency", "Equipment proficiency", feature.Label + " — " + target));
        }
        if (projection["earnedSpellAcquisitionGrants"] is JsonArray spellGrants)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var grant in spellGrants)
                if (Text(grant, "sourceId") is { } id && acquired.TryGetValue(id, out var feature) &&
                    feature.ClassOccurrenceId == occurrenceId &&
                    Text(grant, "targetClassId") == classId &&
                    Text(grant, "targetOccurrenceId") == occurrenceId &&
                    Number(grant, "grantedAtClassLevel") == level &&
                    Text(grant, "grantOccurrenceId") is { Length: > 0 } identity && seen.Add(identity))
                    changes.Add(new("resulting-spell-acquisition", "Additional spell acquisition", feature.Label));
        }
        if (projection["resources"] is JsonArray resources)
            foreach (var resource in resources)
                if (Text(resource, "id") is { Length: > 0 } resourceId && Number(resource, "maximum") is int maximum)
                    changes.Add(new("resulting-resource", resourceId, Number(resource, "spellLevel") is int slotLevel
                        ? $"Maximum {maximum}; slot level {slotLevel}" : $"Maximum {maximum}"));
        return changes;
    }

    private static string? Text(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static int? Number(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
}
