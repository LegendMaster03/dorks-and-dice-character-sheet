using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Transport ordinary saved equipment choices; Core defines the
/// count, eligible targets and actual qualification. No class mechanics here.</summary>
public static class NativeEquipmentChoicePresentation
{
    public const string Prefix = "native-class-equipment.";
    public const string DuplicatePrefix = "native-equipment-duplicate.";

    public static IReadOnlyDictionary<string, string> ReadDuplicateSelections(CharacterStateView? state) =>
        (state?.RulesInputs ?? []).Where(row => row.Kind == CharacterRulesInputKinds.Choice &&
            row.Key.StartsWith(DuplicatePrefix, StringComparison.Ordinal) &&
            row.TextValue is { Length: > 0 and <= 160 })
            .GroupBy(row => row.Key[DuplicatePrefix.Length..], StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count() == 1 ? group.Single().TextValue! : "",
                StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ReadSelections(CharacterStateView? state)
    {
        var choices = new Dictionary<string, List<(int Slot, string Value)>>(StringComparer.Ordinal);
        foreach (var row in state?.RulesInputs ?? [])
        {
            if (row.Kind != CharacterRulesInputKinds.Choice || !row.Key.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            var key = row.Key[Prefix.Length..];
            var last = key.LastIndexOf('/');
            if (last <= 0 || !int.TryParse(key[(last + 1)..], out var slot) || slot is < 1 or > 32 ||
                row.TextValue is not { Length: > 0 and <= 160 } value)
                continue;
            var choice = key[..last];
            if (!choices.TryGetValue(choice, out var values)) choices[choice] = values = [];
            values.Add((slot, value));
        }
        return choices.ToDictionary(p => p.Key,
            p => (IReadOnlyList<string>)p.Value.OrderBy(v => v.Slot)
                .TakeWhile((value, index) => value.Slot == index + 1).Select(v => v.Value).ToArray(),
            StringComparer.Ordinal);
    }

    public static IReadOnlyList<CharacterRuleChoicePresentationView> ReadChoices(JsonNode projection,
        IEnumerable<(string ClassId, string OccurrenceId)> tracks, CharacterStateView? state)
    {
        if (projection["effectiveEquipment"] is not JsonObject equipment) return [];
        var choices = equipment["sourceChoices"] as JsonArray ?? new JsonArray();
        var sourceTracks = tracks.ToDictionary(t => t.OccurrenceId, t => t.ClassId, StringComparer.Ordinal);
        var saved = (state?.RulesInputs ?? []).Where(r => r.Kind == CharacterRulesInputKinds.Choice &&
            r.Key.StartsWith(Prefix, StringComparison.Ordinal)).GroupBy(r => r.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count() == 1 ? g.Single().TextValue : null, StringComparer.Ordinal);
        var result = new List<CharacterRuleChoicePresentationView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var choice in choices.OfType<JsonObject>())
        {
            var key = Text(choice, "choiceKey");
            var separator = key?.IndexOf('/') ?? -1;
            if (key is not { Length: > 0 and <= 250 } ||
                !seen.Add(key) || separator <= 0 ||
                !sourceTracks.TryGetValue(key[..separator], out var source) ||
                choice["count"] is not JsonValue countValue || !countValue.TryGetValue<int>(out var count) ||
                count is < 1 or > 32 || choice["eligibleQualificationIds"] is not JsonArray candidates) continue;
            var eligible = candidates.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var id) ? id : null)
                .OfType<string>().Where(id => id.Length is > 0 and <= 160).Distinct(StringComparer.Ordinal).ToArray();
            var selections = Enumerable.Range(1, count).Select(slot => saved.GetValueOrDefault(Prefix + key + "/" + slot)).ToArray();
            for (var slot = 1; slot <= count; slot++)
            {
                var value = selections[slot - 1];
                var others = selections.Where((_, i) => i != slot - 1).OfType<string>().ToHashSet(StringComparer.Ordinal);
                var status = value is null ? "incomplete" :
                    !eligible.Contains(value, StringComparer.Ordinal) || others.Contains(value) ? "invalid" :
                    "resolved";
                var label = string.Join(" ", key[(separator + 1)..].Split('-').Where(s => s.Length > 0)
                    .Select(s => char.ToUpperInvariant(s[0]) + s[1..]));
                result.Add(new(Prefix + key + "/" + slot, Prefix + key,
                    label + (count > 1 ? " " + slot : ""), "class-equipment-proficiency", status,
                    eligible.Where(id => id == value || !others.Contains(id))
                        .Select(id => new CharacterRuleChoiceOptionPresentationView(id,
                            string.Join(" ", id[(id.LastIndexOf('.') + 1)..].Split('-').Where(s => s.Length > 0)
                                .Select(s => char.ToUpperInvariant(s[0]) + s[1..])))).ToArray(),
                    value, SourceConceptKey: source));
            }
        }
        // A removed source or changed count must not leave a hidden saved choice.
        var activeKeys = result.Select(choice => choice.ChoiceKey).ToHashSet(StringComparer.Ordinal);
        foreach (var (key, value) in saved.Where(p => !activeKeys.Contains(p.Key) && p.Value is not null))
            result.Add(new(key, key, "Obsolete equipment proficiency selection",
                "class-equipment-proficiency", "invalid", [], value));
        var duplicates = ReadDuplicateSelections(state);
        var replacements = equipment["replacements"] as JsonArray ?? new JsonArray();
        var duplicateKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var choice in (equipment["duplicateChoiceOptions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            if (Text(choice, "choiceKey") is not { Length: 64 } key ||
                !key.All(char.IsAsciiHexDigitLower) || !duplicateKeys.Add(key) ||
                Text(choice, "originalQualificationId") is not { Length: > 0 } original ||
                choice["provenance"] is not JsonObject provenance ||
                Text(provenance, "sourceId") is not { Length: > 0 } source ||
                Text(provenance, "sourceOccurrenceId") is not { Length: > 0 } occurrence ||
                Text(provenance, "grantId") is not { Length: > 0 } grant ||
                choice["eligibleQualificationIds"] is not JsonArray eligible) continue;
            var selected = duplicates.GetValueOrDefault(key);
            var accepted = selected is not null && replacements.OfType<JsonObject>().Any(row =>
                Text(row, "originalQualificationId") == original &&
                Text(row, "replacementQualificationId") == selected &&
                row["provenance"] is JsonObject p && Text(p, "sourceId") == source &&
                Text(p, "sourceOccurrenceId") == occurrence && Text(p, "grantId") == grant);
            var classFeature = (projection["grantedFeatures"] as JsonArray)?.OfType<JsonObject>()
                .SingleOrDefault(f => Text(f, "id") == source);
            var owner = classFeature is null ? source : Text(classFeature, "sourceId") ?? source;
            result.Add(new(DuplicatePrefix + key, DuplicatePrefix + key, "Replacement for duplicate " + Label(original),
                "equipment-duplicate-replacement", selected is null ? "incomplete" : accepted ? "resolved" : "invalid",
                eligible.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var id) ? id : null)
                    .OfType<string>().Distinct(StringComparer.Ordinal)
                    .Select(id => new CharacterRuleChoiceOptionPresentationView(id, Label(id))).ToArray(),
                selected, SourceConceptKey: owner));
        }
        // Stale replacement selections stay visible and clearable. Never
        // silently reinterpret them as a different current source occurrence.
        foreach (var (key, selected) in duplicates.Where(p => !duplicateKeys.Contains(p.Key)))
            result.Add(new(DuplicatePrefix + key, DuplicatePrefix + key, "Obsolete equipment replacement",
                "equipment-duplicate-replacement", "invalid", [], selected));
        return result;
    }

    private static string Label(string id) =>
        string.Join(" ", id[(id.LastIndexOf('.') + 1)..].Split('-').Where(s => s.Length > 0)
            .Select(s => char.ToUpperInvariant(s[0]) + s[1..]));

    private static string? Text(JsonObject value, string key) =>
        value[key] is JsonValue item && item.TryGetValue<string>(out var text) ? text : null;
}
