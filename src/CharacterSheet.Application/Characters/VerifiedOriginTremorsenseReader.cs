using System.Text.Json;

namespace CharacterSheet.Application.Characters;

/// <summary>A presentation-only sense from the fresh, matched Origin evaluation.</summary>
public sealed record VerifiedOriginTremorsense(
    string GrantId, string SourceId, string OccurrencePath, int RangeFeet,
    string Activation, IReadOnlyList<string> ContactMaterials, int? DurationMinutes);

public static class VerifiedOriginTremorsenseReader
{
    public static IReadOnlyList<VerifiedOriginTremorsense>? Read(
        JsonElement? projected, string committedProfileJson)
    {
        if (projected is not { ValueKind: JsonValueKind.Object } view ||
            Text(view, "status") != "resolved" ||
            Field(view, "previewOnly").ValueKind != JsonValueKind.True ||
            Field(view, "unresolvedReasons") is not { ValueKind: JsonValueKind.Array } issues ||
            issues.GetArrayLength() != 0 ||
            Field(view, "senses") is not { ValueKind: JsonValueKind.Array } senses)
            return null;

        try
        {
            using var stored = JsonDocument.Parse(committedProfileJson);
            var baseline = Field(stored.RootElement, "underlying");
            if (baseline.ValueKind != JsonValueKind.Object ||
                !JsonElement.DeepEquals(baseline, Field(stored.RootElement, "current")) ||
                Field(baseline, "inherentGrants") is not { ValueKind: JsonValueKind.Array } grants)
                return null;

            var verified = new List<VerifiedOriginTremorsense>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sense in senses.EnumerateArray())
            {
                var grantId = Text(sense, "grantId");
                var source = Text(sense, "sourceId");
                var path = Text(sense, "occurrencePath");
                var definition = Text(sense, "definitionId");
                var activation = Text(sense, "activation");
                if (grantId is null || source is null || path is null || definition is null ||
                    !ids.Add(grantId) || Number(sense, "rangeFeet") is not int range)
                    return null;
                var matches = grants.EnumerateArray().Where(g => Text(g, "id") == grantId).ToArray();
                if (matches.Length != 1) return null;
                var grant = matches[0];
                var identity = Field(grant, "identity");
                var occurrence = Field(identity, "occurrence");
                var grantSource = Field(occurrence, "source");
                var effect = Field(grant, "effectiveValue");
                if (!EnumIs(identity, "kind", "Trait", 1) ||
                    Text(identity, "mechanicalDefinitionId") != definition ||
                    Text(occurrence, "occurrencePath") != path ||
                    !EnumIs(grantSource, "kind", "Native", 0) || Text(grantSource, "id") != source ||
                    Text(effect, "sense") != "tremorsense" || Text(effect, "activation") != activation ||
                    !JsonElement.DeepEquals(effect, Field(sense, "completeEffect")))
                    return null;

                IReadOnlyList<string>? materials;
                int? minutes = null;
                if (activation == "passive")
                {
                    materials = Materials(sense, "requiresSharedContact");
                    if (Number(effect, "rangeFeet") != range ||
                        !JsonElement.DeepEquals(Field(effect, "requiresSharedContact"),
                            Field(sense, "requiresSharedContact")))
                        return null;
                }
                else if (activation == "bonus-action")
                {
                    materials = Materials(sense, "contactMaterials");
                    minutes = Number(sense, "durationMinutes");
                    var subTrait = Field(Field(grant, "parameters"), "subTrait");
                    if (materials is null || minutes is null || Number(effect, "durationMinutes") != minutes ||
                        Text(sense, "usesFormula") != "proficiency-bonus" ||
                        Text(sense, "recharge") != "long-rest" ||
                        Text(sense, "resourcePoolOwnerGrantId") != grantId ||
                        (subTrait.ValueKind == JsonValueKind.Object
                            ? Number(subTrait, "rangeFeet") != range ||
                              !JsonElement.DeepEquals(Field(subTrait, "contactMaterials"), Field(sense, "contactMaterials"))
                            : Number(effect, "rangeFeet") != range ||
                              materials.Count != 1 || materials[0] != Text(effect, "requiresContact")))
                        return null;
                }
                else return null;

                if (materials is null) return null;
                verified.Add(new(grantId, source, path, range, activation, materials, minutes));
            }
            return verified.Count > 0 ? verified : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IReadOnlyList<string>? Materials(JsonElement source, string name) =>
        Field(source, name) is { ValueKind: JsonValueKind.Array } items && items.GetArrayLength() > 0 &&
        items.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString()))
            ? items.EnumerateArray().Select(e => e.GetString()!).ToArray() : null;

    private static JsonElement Field(JsonElement source, string name) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty(name, out var value) ? value : default;

    private static string? Text(JsonElement source, string name) =>
        Field(source, name) is { ValueKind: JsonValueKind.String } value &&
        value.GetString() is { Length: > 0 and <= 500 } text ? text : null;

    private static int? Number(JsonElement source, string name) =>
        Field(source, name) is { ValueKind: JsonValueKind.Number } value &&
        value.TryGetInt32(out var n) && n is > 0 and <= 1_000_000 ? n : null;

    private static bool EnumIs(JsonElement source, string name, string label, int number) =>
        Field(source, name) is var value &&
        (value.ValueKind == JsonValueKind.String && value.GetString() == label ||
         value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) && n == number);
}
