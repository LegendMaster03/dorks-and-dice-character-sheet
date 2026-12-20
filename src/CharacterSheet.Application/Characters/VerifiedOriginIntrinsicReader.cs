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
    IReadOnlyList<VerifiedOriginSkillProficiency>? SkillProficiencies = null,
    IReadOnlyList<VerifiedOriginSkillModifier>? SkillModifiers = null,
    VerifiedOriginHitPointContribution? HitPointContribution = null,
    IReadOnlyList<VerifiedOriginTremorsense>? Tremorsense = null,
    VerifiedOriginDarkvision? Darkvision = null)
{
    // Invoked only after the existing establishment verifier has matched the
    // complete authorized profile against its exact saved draft. Revision 1
    // here is the prospective projection identity, not a committed revision.
    internal static VerifiedOriginProjectionContext? ReadPlanned(JsonElement response,
        string rulesetId, string fingerprint, string profile, bool construct)
    {
        if (response.ValueKind != JsonValueKind.Object ||
            !response.TryGetProperty("rulesetId", out var ruleset) || ruleset.GetString() != rulesetId ||
            !response.TryGetProperty("fingerprint", out var version) || version.GetString() != fingerprint)
            return null;
        JsonElement? Field(string key) => response.TryGetProperty(key, out var value) ? value : null;
        var intrinsics = VerifiedOriginIntrinsicReader.Read(Field("intrinsics"), profile, construct);
        if (intrinsics is null) return null;
        var hp = Field("originHitPointContribution");
        var contribution = VerifiedOriginHitPointContribution.Read(hp);
        return new(rulesetId, fingerprint, intrinsics,
            VerifiedOriginVisionReader.Read(Field("vision"), profile), 1,
            VerifiedOriginHitPointContribution.CheckCoverage(
                VerifiedOriginNumericCoverage.Read(Field("primaryProjectionCoverage")), hp, contribution),
            VerifiedOriginSkillProficiency.Read(Field("skillProficiencies")),
            VerifiedOriginSkillModifier.Read(Field("passiveEntitlements")), contribution,
            construct ? null : VerifiedOriginTremorsenseReader.Read(Field("tremorsense"), profile));
    }
}

/// <summary>Typed native HP progression from a matched committed Origin.</summary>
public sealed record VerifiedOriginHitPointContribution(string GrantId, string Formula, int? PerLevelBonus)
{
    public static VerifiedOriginHitPointContribution? Read(JsonElement? input)
    {
        if (input is not { ValueKind: JsonValueKind.Object } value ||
            !value.TryGetProperty("grantId", out var grant) || grant.ValueKind != JsonValueKind.String ||
            grant.GetString() is not { Length: > 0 and <= 500 } id ||
            !value.TryGetProperty("formula", out var formula) || formula.ValueKind != JsonValueKind.String)
            return null;
        var kind = formula.GetString();
        int? rate = null;
        if (value.TryGetProperty("perLevelBonus", out var raw) && raw.ValueKind != JsonValueKind.Null)
        {
            if (raw.ValueKind != JsonValueKind.Number || !raw.TryGetInt32(out var amount)) return null;
            rate = amount;
        }
        return kind switch
        {
            "per-character-level" when rate is > 0 and <= 1_000_000 => new(id, kind, rate),
            "half-character-level-minimum-one" when rate is null => new(id, kind, null),
            _ => null
        };
    }

    public static VerifiedOriginNumericCoverage? CheckCoverage(
        VerifiedOriginNumericCoverage? coverage, JsonElement? raw, VerifiedOriginHitPointContribution? parsed) =>
        raw is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } && parsed is null && coverage is not null
            ? coverage with { MaximumHitPoints = false } : coverage;
}

/// <summary>Read only typed fixed bonuses from a fresh matched Origin evaluation.</summary>
public sealed record VerifiedOriginSkillModifier(
    string SkillId, int Amount, string GrantId, string SourceId, string OccurrencePath)
{
    public static IReadOnlyList<VerifiedOriginSkillModifier>? Read(JsonElement? passiveEntitlements)
    {
        if (passiveEntitlements is not { ValueKind: JsonValueKind.Object } view ||
            Text(view, "status") is not ("resolved" or "none") ||
            !view.TryGetProperty("previewOnly", out var preview) || preview.ValueKind != JsonValueKind.True ||
            !view.TryGetProperty("traits", out var traits) || traits.ValueKind != JsonValueKind.Array ||
            traits.GetArrayLength() > 500)
            return null;
        var result = new List<VerifiedOriginSkillModifier>();
        var occurrences = new HashSet<(string Grant, string Skill)>();
        var traitIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var trait in traits.EnumerateArray())
        {
            var grant = Text(trait, "grantId");
            var source = Text(trait, "sourceId");
            var path = Text(trait, "occurrencePath");
            if (string.IsNullOrWhiteSpace(grant) || !traitIds.Add(grant) ||
                string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(path) ||
                !trait.TryGetProperty("skillBonuses", out var bonuses) || bonuses.ValueKind != JsonValueKind.Array)
                return null;
            foreach (var bonus in bonuses.EnumerateArray())
            {
                var id = Text(bonus, "skillId");
                if (string.IsNullOrWhiteSpace(id) || !id.StartsWith("skill.", StringComparison.Ordinal) ||
                    !occurrences.Add((grant, id)) || !bonus.TryGetProperty("amount", out var raw) ||
                    raw.ValueKind != JsonValueKind.Number || !raw.TryGetInt32(out var amount) ||
                    amount is <= 0 or > 1_000_000 || result.Count >= 500)
                    return null;
                result.Add(new(id, amount, grant, source, path));
            }
        }
        return Text(view, "status") == "none" && traits.GetArrayLength() != 0 ? null : result;
    }

    private static string? Text(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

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
