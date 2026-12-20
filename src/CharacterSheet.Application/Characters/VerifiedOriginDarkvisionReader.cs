using System.Text.Json;

namespace CharacterSheet.Application.Characters;

/// <summary>Innate range from a fresh, matched Origin evaluation, not a visibility result.</summary>
public sealed record VerifiedOriginDarkvision(
    string GrantId, string SourceId, string OccurrencePath, int RangeFeet,
    bool RequiresSunlightSensitivity)
{
    public SourceAttributionPresentationView? ExtensionSource { get; init; }

    internal CalculatedMechanicalValuePresentationView ToSense() => new("sense.darkvision", "Darkvision",
        RequiresSunlightSensitivity
            ? $"{RangeFeet} ft; Sunlight Sensitivity in direct, unprotected sunlight"
            : $"{RangeFeet} ft",
        SourceAttributions: ExtensionSource is { } extension
            ? [Source(GrantId, SourceId, OccurrencePath), extension]
            : [Source(GrantId, SourceId, OccurrencePath)]);

    internal static SourceAttributionPresentationView Source(string grant, string source, string path) =>
        new("origin-grant:" + grant, "Native Species/Ancestry trait",
            Detail: source + path, PresentationRequired: true);
}

public static class VerifiedOriginDarkvisionReader
{
    public static VerifiedOriginDarkvision? Read(JsonElement? projection, string profileJson,
        int? verifiedTotalLevel = null)
    {
        if (projection is not { ValueKind: JsonValueKind.Object } view ||
            Text(view, "status") != "resolved" ||
            Field(view, "previewOnly").ValueKind != JsonValueKind.True ||
            !EmptyArray(view, "unresolvedReasons") ||
            Field(view, "darkvision") is not { ValueKind: JsonValueKind.Object } vision ||
            Number(vision, "rangeFeet") is not int range || range <= 0 ||
            Number(vision, "baseRangeFeet") is not int baseRange ||
            Field(vision, "extensions") is not { ValueKind: JsonValueKind.Array } extensions ||
            extensions.GetArrayLength() > 1 ||
            Number(view, "innateSensitivityThresholdFeet") is not int threshold ||
            Text(vision, "grantId") is not string grantId ||
            Text(vision, "sourceId") is not string sourceId ||
            Text(vision, "occurrencePath") is not string path)
            return null;

        // The catalog owns the threshold and effects. This read never applies
        // conditions or claims visibility in an encounter.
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

            var all = grants.EnumerateArray().ToArray();
            var bases = all.Where(g => Text(Field(g, "identity"), "intrinsicSlotId") == "darkvisionFeet")
                .ToArray();
            if (bases.Length != (baseRange == 0 ? 0 : 1)) return null;
            if (baseRange > 0 && (!EnumIs(Field(bases[0], "identity"), "kind", "Intrinsic", 0) ||
                Number(bases[0], "effectiveValue") != baseRange ||
                !MatchesGrant(bases[0], grantId, sourceId, path)))
                return null;

            var verified = new VerifiedOriginDarkvision(grantId, sourceId, path, range, sensitive);
            if (extensions.GetArrayLength() == 0)
                return baseRange == range ? verified : null;

            // Same committed profile, an exact verified total character level,
            // and the same authored trait payload from the live Core projector.
            // A raw range or a feature name is never evidence of an unlock.
            var extension = extensions[0];
            var effect = Field(extension, "completeEffect");
            if (verifiedTotalLevel is not (> 0 and <= 1000) ||
                Number(extension, "requiredCharacterLevel") is not int unlock ||
                unlock is <= 0 || verifiedTotalLevel < unlock ||
                Number(effect, "requiredCharacterLevel") != unlock ||
                Number(extension, "standaloneRangeFeet") is not int standalone || standalone <= 0 ||
                Number(effect, "rangeFeet") != standalone ||
                Number(extension, "addedRangeFeet") is not int added || added <= 0 ||
                Number(effect, "addToExistingDarkvisionFeet") != added ||
                Text(effect, "sense") != "darkvision" || Text(effect, "stacking") != "once-per-feature" ||
                range != (baseRange == 0 ? standalone : baseRange + added) ||
                Text(extension, "grantId") is not string extensionId ||
                Text(extension, "sourceId") is not string extensionSource ||
                Text(extension, "occurrencePath") is not string extensionPath ||
                (baseRange == 0 && (grantId != extensionId || sourceId != extensionSource || path != extensionPath)) ||
                (baseRange > 0 && grantId == extensionId))
                return null;

            var matches = all.Where(g => Text(g, "id") == extensionId).ToArray();
            if (matches.Length != 1) return null;
            var trait = matches[0];
            var identity = Field(trait, "identity");
            if (!EnumIs(identity, "kind", "Trait", 1) ||
                Text(identity, "mechanicalDefinitionId") != "trait.cavernous-sight" ||
                !MatchesGrant(trait, extensionId, extensionSource, extensionPath) ||
                !JsonElement.DeepEquals(Field(trait, "effectiveValue"), effect))
                return null;

            return baseRange == 0 ? verified : verified with
            {
                ExtensionSource = VerifiedOriginDarkvision.Source(extensionId, extensionSource, extensionPath)
            };
        }
        catch (JsonException) { return null; }
    }

    private static bool MatchesGrant(JsonElement grant, string grantId, string sourceId, string path)
    {
        var occurrence = Field(Field(grant, "identity"), "occurrence");
        var source = Field(occurrence, "source");
        return Text(grant, "id") == grantId &&
            EnumIs(source, "kind", "Native", 0) &&
            Text(source, "id") == sourceId && Text(occurrence, "occurrencePath") == path;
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
