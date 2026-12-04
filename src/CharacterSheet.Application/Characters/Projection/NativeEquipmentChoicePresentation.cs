using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Transport ordinary saved equipment choices; Core defines the
/// count, eligible targets and actual qualification. No class mechanics here.</summary>
public static class NativeEquipmentChoicePresentation
{
    public const string Prefix = "native-class-equipment.";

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
            p => (IReadOnlyList<string>)p.Value.OrderBy(v => v.Slot).Select(v => v.Value).ToArray(),
            StringComparer.Ordinal);
    }

    public static IReadOnlyList<CharacterRuleChoicePresentationView> ReadChoices(JsonNode projection,
        IEnumerable<(string ClassId, string OccurrenceId)> tracks, CharacterStateView? state)
    {
        if (projection["effectiveEquipment"]?["sourceChoices"] is not JsonArray choices) return [];
        var sourceTracks = tracks.ToDictionary(t => t.OccurrenceId, t => t.ClassId, StringComparer.Ordinal);
        var saved = (state?.RulesInputs ?? []).Where(r => r.Kind == CharacterRulesInputKinds.Choice &&
            r.Key.StartsWith(Prefix, StringComparison.Ordinal)).GroupBy(r => r.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count() == 1 ? g.Single().TextValue : null, StringComparer.Ordinal);
        var result = new List<CharacterRuleChoicePresentationView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var choice in choices.OfType<JsonObject>())
        {
            if (Text(choice, "choiceKey") is not { Length: > 0 and <= 250 } key ||
                !seen.Add(key) || key.IndexOf('/') is not int separator || separator <= 0 ||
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
        return result;
    }

    private static string? Text(JsonObject value, string key) =>
        value[key] is JsonValue item && item.TryGetValue<string>(out var text) ? text : null;
}
