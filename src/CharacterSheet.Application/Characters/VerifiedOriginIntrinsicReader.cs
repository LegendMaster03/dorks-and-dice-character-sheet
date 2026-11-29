using System.Text.Json;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// The exact committed native grant for a verified intrinsic entitlement.
/// Provenance is informational and cannot execute a mechanical operation.
/// </summary>
public sealed record VerifiedOriginIntrinsicGrant(
    string GrantId, string SourceId, string OccurrencePath);

/// <summary>
/// Verified native scalars read from the exact committed Origin grants.
/// A browser preview alone cannot authorize these values.
/// </summary>
public sealed record VerifiedOriginIntrinsics(
    string CreatureType, string Size, int? BaseWalkingSpeedFeet,
    VerifiedOriginIntrinsicGrant? CreatureTypeGrant = null,
    VerifiedOriginIntrinsicGrant? SizeGrant = null,
    VerifiedOriginIntrinsicGrant? WalkingSpeedGrant = null);

/// <summary>
/// A revalidated Origin intrinsic payload belongs to one exact native catalog
/// snapshot. Character projection must use that same ruleset and fingerprint,
/// or drop the Origin scalars rather than mixing independently loaded versions.
/// </summary>
public sealed record VerifiedOriginProjectionContext(
    string RulesetId, string Fingerprint, VerifiedOriginIntrinsics Intrinsics,
    VerifiedOriginLowLightVision? LowLightVision = null,
    long? CommittedRevision = null,
    VerifiedOriginNumericCoverage? NumericCoverage = null,
    IReadOnlyList<VerifiedOriginSkillProficiency>? SkillProficiencies = null);

public sealed record VerifiedOriginSkillProficiency(
    string SkillId, string GrantId, string SourceId, string OccurrencePath)
{
    /// <summary>Consume the native entitlement projection from the same revalidated profile.
    /// A missing/unresolved view is not evidence of no proficiency grants.</summary>
    public static IReadOnlyList<VerifiedOriginSkillProficiency>? Read(JsonElement? native)
    {
        if (native is not { ValueKind: JsonValueKind.Object } value ||
            !value.TryGetProperty("status", out var status) ||
            status.ValueKind != JsonValueKind.String ||
            status.GetString() is not ("resolved" or "none") ||
            !value.TryGetProperty("proficiencies", out var entries) || entries.ValueKind != JsonValueKind.Array)
            return null;
        var result = new List<VerifiedOriginSkillProficiency>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries.EnumerateArray())
        {
            string? ReadText(string key) => entry.ValueKind == JsonValueKind.Object &&
                entry.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String
                    ? field.GetString() : null;
            var skill = ReadText("skillId");
            var grant = ReadText("grantId");
            var source = ReadText("sourceId");
            var path = ReadText("occurrencePath");
            if (string.IsNullOrWhiteSpace(skill) || !skill.StartsWith("skill.", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(grant) || !ids.Add(grant) ||
                string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(path))
                return null;
            result.Add(new(skill, grant, source, path));
        }
        return status.GetString() == "none" && result.Count != 0 ? null : result;
    }
}

public static class VerifiedOriginIntrinsicReader
{
    public static VerifiedOriginIntrinsics? Read(
        JsonElement? nativeIntrinsics, string committedProfileJson,
        bool constructStaticOnly = false)
    {
        if (nativeIntrinsics is not { ValueKind: JsonValueKind.Object } response ||
            !BooleanIs(response, "previewOnly", true) ||
            !response.TryGetProperty("unresolvedSlots", out var unresolved) ||
            unresolved.ValueKind != JsonValueKind.Array)
            return null;
        if (constructStaticOnly)
        {
            if (!TextIs(response, "status", "partial") || unresolved.GetArrayLength() != 1 ||
                unresolved[0].ValueKind != JsonValueKind.String ||
                unresolved[0].GetString() != "construct-operating-movement-unresolved" ||
                response.TryGetProperty("walkingSpeedFeet", out var reportedWalk) &&
                    reportedWalk.ValueKind != JsonValueKind.Null)
                return null;
        }
        else if (!TextIs(response, "status", "resolved") || unresolved.GetArrayLength() != 0)
            return null;

        try
        {
            using var committed = JsonDocument.Parse(committedProfileJson);
            var profile = committed.RootElement;
            if (profile.ValueKind != JsonValueKind.Object ||
                !profile.TryGetProperty("underlying", out var underlying) ||
                !profile.TryGetProperty("current", out var current) ||
                underlying.ValueKind != JsonValueKind.Object ||
                current.ValueKind != JsonValueKind.Object ||
                !JsonElement.DeepEquals(underlying, current) ||
                !current.TryGetProperty("inherentGrants", out var grants) ||
                grants.ValueKind != JsonValueKind.Array)
                return null;

            var type = Value("creatureType", JsonValueKind.String);
            var size = Value("size", JsonValueKind.String);
            if (type is null || size is null ||
                string.IsNullOrWhiteSpace(type.Value.Value.GetString()) ||
                string.IsNullOrWhiteSpace(size.Value.Value.GetString()))
                return null;
            if (constructStaticOnly)
                return new(type.Value.Value.GetString()!, size.Value.Value.GetString()!,
                    null, type.Value.Grant, size.Value.Grant);
            var walk = Value("walkingSpeedFeet", JsonValueKind.Number);
            if (walk is null || !walk.Value.Value.TryGetInt32(out var speed) ||
                speed is < 0 or > 1_000_000)
                return null;
            return new(type.Value.Value.GetString()!,
                size.Value.Value.GetString()!, speed,
                type.Value.Grant, size.Value.Grant, walk.Value.Grant);

            (JsonElement Value, VerifiedOriginIntrinsicGrant Grant)? Value(
                string slot, JsonValueKind requiredKind)
            {
                if (!response.TryGetProperty(slot, out var projected) ||
                    projected.ValueKind != JsonValueKind.Object ||
                    !projected.TryGetProperty("value", out var value) ||
                    value.ValueKind != requiredKind ||
                    !TryText(projected, "grantId", out var grantId) ||
                    !TryText(projected, "sourceId", out var sourceId) ||
                    !TryText(projected, "occurrencePath", out var path))
                    return null;

                var matching = grants.EnumerateArray()
                    .Where(grant => grant.ValueKind == JsonValueKind.Object &&
                        grant.TryGetProperty("id", out var id) &&
                        id.ValueKind == JsonValueKind.String &&
                        id.GetString() == grantId).ToArray();
                if (matching.Length != 1) return null;
                var entry = matching[0];
                if (!entry.TryGetProperty("effectiveValue", out var oldValue) ||
                    !JsonElement.DeepEquals(oldValue, value) ||
                    !entry.TryGetProperty("identity", out var identity) ||
                    identity.ValueKind != JsonValueKind.Object ||
                    !TextIs(identity, "intrinsicSlotId", slot) ||
                    !identity.TryGetProperty("kind", out var kind) ||
                    !EnumIs(kind, "Intrinsic", 0) ||
                    !identity.TryGetProperty("occurrence", out var occurrence) ||
                    occurrence.ValueKind != JsonValueKind.Object ||
                    !TextIs(occurrence, "occurrencePath", path) ||
                    !occurrence.TryGetProperty("source", out var source) ||
                    source.ValueKind != JsonValueKind.Object ||
                    !TextIs(source, "id", sourceId) ||
                    !source.TryGetProperty("kind", out var sourceKind) ||
                    !EnumIs(sourceKind, "Native", 0))
                    return null;

                return (value, new VerifiedOriginIntrinsicGrant(
                    grantId!, sourceId!, path!));
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool EnumIs(JsonElement value, string label, int ordinal) =>
        value.ValueKind == JsonValueKind.String && value.GetString() == label ||
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var index) &&
            index == ordinal;

    private static bool BooleanIs(JsonElement parent, string property, bool expected) =>
        parent.TryGetProperty(property, out var value) &&
        value.ValueKind == (expected ? JsonValueKind.True : JsonValueKind.False);

    private static bool TextIs(JsonElement parent, string property, string expected) =>
        parent.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() == expected;

    private static bool TryText(JsonElement parent, string property, out string? text)
    {
        text = null;
        if (!parent.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(text = value.GetString()))
            return false;
        return true;
    }
}

/// <summary>
/// Coverage of the Origin contribution layer only, from a fresh, authenticated
/// native review. A false field means that its effective value is not established.
/// </summary>
public sealed record VerifiedOriginNumericCoverage(
    bool AbilityScores, bool SavingThrows, bool Initiative,
    bool MaximumHitPoints, bool TrainingTotals, bool Defenses)
{
    public static VerifiedOriginNumericCoverage? Read(JsonElement? evaluated)
    {
        if (evaluated is not { ValueKind: JsonValueKind.Object } value ||
            !value.TryGetProperty("status", out var status) ||
            status.ValueKind != JsonValueKind.String || status.GetString() != "resolved" ||
            !value.TryGetProperty("previewOnly", out var preview) ||
            preview.ValueKind != JsonValueKind.True)
            return null;
        string[] names = ["abilityScores", "savingThrows", "initiative",
            "maximumHitPoints", "trainingTotals", "defenses"];
        var flags = new bool[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            if (!value.TryGetProperty(names[i], out var flag) ||
                flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return null;
            flags[i] = flag.GetBoolean();
        }
        return new(flags[0], flags[1], flags[2], flags[3], flags[4], flags[5]);
    }
}
