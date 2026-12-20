using System.Text.Json;

namespace CharacterSheet.Application.Characters;

/// <summary>Innate range from a fresh, matched Origin evaluation, not a visibility result.</summary>
public sealed record VerifiedOriginDarkvision(
    string GrantId, string SourceId, string OccurrencePath, int RangeFeet,
    bool RequiresSunlightSensitivity);

public static class VerifiedOriginDarkvisionReader
{
    public static VerifiedOriginDarkvision? Read(JsonElement? projection, string profileJson)
    {
        if (projection is not { ValueKind: JsonValueKind.Object } view ||
            Text(view, "status") != "resolved" ||
            Field(view, "previewOnly").ValueKind != JsonValueKind.True ||
            !EmptyArray(view, "unresolvedReasons") ||
            Field(view, "darkvision") is not { ValueKind: JsonValueKind.Object } vision ||
            Number(vision, "rangeFeet") is not int range || range <= 0 ||
            Number(vision, "baseRangeFeet") != range || !EmptyArray(vision, "extensions") ||
            Number(view, "innateSensitivityThresholdFeet") is not int threshold ||
            Text(vision, "grantId") is not string grantId ||
            Text(vision, "sourceId") is not string sourceId ||
            Text(vision, "occurrencePath") is not string path)
            return null;

        // The catalog owns the threshold and effects. This reader only
        // verifies the native baseline; it does not unlock level-based
        // additions or apply conditions based on encounter lighting.
        var sunlight = Field(view, "requiredSunlightSensitivity");
        var sensitive = range > threshold;
        if (sensitive
            ? Text(sunlight, "traitDefinitionId") is null ||
              Text(sunlight, "conditionId") != "condition.dazzled" ||
              Text(sunlight, "trigger") != "direct-unprotected-sunlight" ||
              Text(sunlight, "end") != "remove-exposure-or-use-effective-protection"
            : sunlight.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            return null;

        try
        {
            using var saved = JsonDocument.Parse(profileJson);
            var baseline = Field(saved.RootElement, "underlying");
            if (baseline.ValueKind != JsonValueKind.Object ||
                !JsonElement.DeepEquals(baseline, Field(saved.RootElement, "current")) ||
                Field(baseline, "inherentGrants") is not { ValueKind: JsonValueKind.Array } grants)
                return null;

            var matching = grants.EnumerateArray()
                .Where(g => Text(Field(g, "identity"), "intrinsicSlotId") == "darkvisionFeet")
                .ToArray();
            if (matching.Length != 1) return null;
            var grant = matching[0];
            var identity = Field(grant, "identity");
            var occurrence = Field(identity, "occurrence");
            var source = Field(occurrence, "source");
            if (Text(grant, "id") != grantId ||
                !EnumIs(identity, "kind", "Intrinsic", 0) ||
                !EnumIs(source, "kind", "Native", 0) ||
                Text(source, "id") != sourceId || Text(occurrence, "occurrencePath") != path ||
                Number(grant, "effectiveValue") != range)
                return null;
            return new(grantId, sourceId, path, range, sensitive);
        }
        catch (JsonException) { return null; }
    }

    private static JsonElement Field(JsonElement source, string name) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty(name, out var value) ? value : default;
    private static string? Text(JsonElement source, string name) =>
        Field(source, name) is { ValueKind: JsonValueKind.String } value &&
        value.GetString() is { Length: > 0 and <= 500 } text ? text : null;
    private static int? Number(JsonElement source, string name) =>
        Field(source, name) is { ValueKind: JsonValueKind.Number } value &&
        value.TryGetInt32(out var n) && n is >= 0 and <= 1_000_000 ? n : null;
    private static bool EmptyArray(JsonElement source, string name) =>
        Field(source, name) is { ValueKind: JsonValueKind.Array } value && value.GetArrayLength() == 0;
    private static bool EnumIs(JsonElement source, string name, string label, int number) =>
        Field(source, name) is var value &&
        (value.ValueKind == JsonValueKind.String && value.GetString() == label ||
         value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) && n == number);
}
