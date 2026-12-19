using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Display only authored positive grants. A partial composition is not a
/// nonproficiency result or proof of an exact mastery level.</summary>
internal static class NativeTrainingCardProjection
{
    internal static IReadOnlyList<CalculatedMechanicalValuePresentationView>? Read(
        IReadOnlyList<CalculatedMechanicalValuePresentationView>? existing, JsonNode? equipment, JsonNode? life)
    {
        var values = new List<CalculatedMechanicalValuePresentationView>(existing ?? []);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (Text(equipment, "status") is "resolved" or "partial" &&
            equipment?["trainingSummary"] is JsonArray { Count: <= 1500 } summary)
        {
            foreach (var item in summary)
            {
                if (Text(item, "id") is not { Length: > 0 and <= 160 } id ||
                    Text(item, "name") is not { Length: > 0 and <= 160 } name ||
                    Text(item, "category") is not ("weapon" or "armor" or "shield") ||
                    item?["establishedOnly"] is not JsonValue scope ||
                    !scope.TryGetValue<bool>(out var partial) || !seen.Add(id)) continue;
                var category = Text(item, "category");
                var mastery = item?["masteryLevel"] is JsonValue amount &&
                    amount.TryGetValue<int>(out var level) && level > 0 ? level : 0;
                var status = !partial && category == "weapon" && mastery > 0
                    ? "Trained · Mastery " + mastery : "Trained";
                values.Add(new("training." + category + "." + id, name, status));
            }
        }
        // Only use the source resolver’s explicit learned-language grants, not
        // choices, descriptions, a species label, or the language catalog itself.
        if (life?["resolvedLanguageGrants"] is JsonArray { Count: <= 1500 } grants)
            foreach (var grant in grants)
                if (Text(grant, "kind") == "language" && Text(grant, "targetId") is { Length: > 0 and <= 100 } language &&
                    seen.Add("language:" + language))
                {
                    var token = language[(language.LastIndexOf('.') + 1)..];
                    if (token.Length == 0 || token.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) continue;
                    var label = string.Join(" ", token.Split('-', StringSplitOptions.RemoveEmptyEntries)
                        .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
                    if (label.Length > 0) values.Add(new("training.language." + language, label, "Known"));
                }
        return values.Count > 0 ? values : null;
    }

    private static string? Text(JsonNode? node, string key) => node is JsonObject obj &&
        obj[key] is JsonValue value && value.TryGetValue<string>(out var str) ? str : null;
}
