using System.Text.Json;
using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Checks a saved direct first-party Origin against its current canonical replay
/// for character presentation. Narrative text is not a mechanical entitlement.
/// Only the two documented binding aliases from the canonical trait migration
/// may normalize; the active bindings, selected values, effects and provenance
/// must still match. This comparer does not authorize inheritance or a write.
/// </summary>
public static class CommittedOriginPresentationReplay
{
    private static readonly JsonNode ResistanceBinding = JsonNode.Parse("""
        {"lookup":"nearest","sourceField":"damageType"}
        """)!;
    private static readonly JsonNode DescendantSpellAbilityBinding = JsonNode.Parse("""
        {"lookup":"manifested-intrinsic","intrinsicSlot":"spellcastingAbility","scope":"descendant"}
        """)!;

    public static bool Matches(JsonElement historical, JsonElement current)
    {
        if (JsonElement.DeepEquals(historical, current)) return true;
        try
        {
            return Normalize(historical) is { } prior && Normalize(current) is { } fresh &&
                JsonNode.DeepEquals(prior, fresh);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    private static JsonObject? Normalize(JsonElement profile)
    {
        if (profile.ValueKind != JsonValueKind.Object ||
            !profile.TryGetProperty("underlying", out var stock) || stock.ValueKind != JsonValueKind.Object ||
            !profile.TryGetProperty("current", out var active) ||
            !JsonElement.DeepEquals(stock, active) || JsonNode.Parse(profile.GetRawText()) is not JsonObject copy)
            return null;

        foreach (var name in new[] { "underlying", "current" })
        {
            if (copy[name]?["inherentGrants"] is not JsonArray grants) return null;
            foreach (var node in grants)
            {
                if (node is not JsonObject grant || grant["identity"] is not JsonObject identity ||
                    !Ordinal(identity["kind"], 1) ||
                    identity["occurrence"] is not JsonObject occurrence ||
                    occurrence["source"] is not JsonObject source || !Ordinal(source["kind"], 0) ||
                    Text(source["id"]) is not { Length: > 0 } ||
                    Text(identity["mechanicalDefinitionId"]) is not { } id ||
                    grant["effectiveValue"] is not JsonObject value ||
                    Text(value["id"]) is not { } localId || id != "trait." + localId ||
                    grant["authorization"] is not JsonObject basis || !Ordinal(basis["adjudication"], 0) ||
                    !value.Any(p => p.Key is not ("id" or "name" or "description")))
                    continue;

                if (Text(value["description"]) is not null) value.Remove("description");

                if (id == "trait.damage-type-resistance" &&
                    value["damageResistance"] is JsonObject resistance &&
                    Text(grant["parameters"]?["damageType"]) is { Length: > 0 } &&
                    JsonNode.DeepEquals(value["originBindings"]?["damageType"], ResistanceBinding))
                {
                    if (Text(resistance["damageTypeFrom"]) == "selected-dragonborn-leaf")
                        resistance["damageTypeFrom"] = "damageType";
                    if (!value.ContainsKey("name"))
                        value["name"] = "Damage Type Resistance";
                }

                if (id == "trait.otherworldly-presence" && Text(source["id"]) == "species.tiefling" &&
                    Text(value["spellcastingAbilityFrom"]) == "selected-tiefling-ancestry" &&
                    Text(grant["parameters"]?["spellcastingAbility"]) is "intelligence" or "wisdom" or "charisma" &&
                    JsonNode.DeepEquals(value["originBindings"]?["spellcastingAbility"], DescendantSpellAbilityBinding))
                    value["spellcastingAbilityFrom"] = "spellcastingAbility";
            }
        }
        return copy;
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool Ordinal(JsonNode? node, int expected) =>
        node is JsonValue value && value.TryGetValue<int>(out var n) && n == expected;
}
