using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Common independently verified living-character health inputs.
/// This builds evidence from a trusted primary projection and exact saved
/// values, never recalculates health, initializes missing pools, or authorizes
/// an operation. Rest and local magic share this boundary.</summary>
public sealed record NativeVerifiedHealthSnapshot(JsonElement Health, JsonNode? OrdinaryCasting,
    IReadOnlyDictionary<Guid, (int Faces, int Remaining)> PoolBalances);
public sealed record NativeVerifiedHealthPreparation(NativeVerifiedHealthSnapshot? Snapshot = null, string? Reason = null);
public static class NativeVerifiedHealthSnapshotBuilder
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public static NativeVerifiedHealthPreparation Prepare(CharacterStateView state, VerifiedNativeRestPrimarySnapshot primary)
    {
        NativeVerifiedHealthPreparation Fail(string reason) => new(Reason: reason);
        if (state.ReadOnly || state.CharacterId != primary.CharacterId ||
            state.MutationRevision is not long revision || revision < 0 || revision == long.MaxValue ||
            primary.CharacterRevision != revision || primary.OriginRevision < 0 ||
            primary.Fingerprint is not { Length: 64 } fingerprint ||
            !fingerprint.All(char.IsAsciiHexDigitLower) ||
            state.CurrentHitPoints is not (> 0 and <= 1_000_000) ||
            state.DeathSaves.Successes != 0 || state.DeathSaves.Failures != 0 ||
            state.Conditions.Count != 0)
            return Fail("health-snapshot-unresolved");
        var projection = primary.Projection;
        try
        {
            if (Int(projection, "contractVersion") != 1 ||
                Text(projection, "rulesetId") != "first-party-001" ||
                Text(projection, "fingerprint") != fingerprint ||
                Text(projection, "status") is not ("partial" or "resolved") ||
                projection["values"] is not JsonObject values ||
                Text(values["hit-points.maximum"], "status") != "resolved" ||
                Int(values["hit-points.maximum"], "value") is not (> 0 and <= 1_000_000) ||
                Text(projection["hitDieEntitlements"], "status") != "resolved" ||
                projection["hitDieEntitlements"]?["pools"] is not JsonArray { Count: >= 1 and <= 100 } entitlements)
                return Fail("native-health-projection-unresolved");
            var maximum = Int(values["hit-points.maximum"], "value")!.Value;
            if (state.CurrentHitPoints > maximum) return Fail("current-hp-exceeds-maximum");
            var saved = state.RulesInputs ?? [];
            var magicRows = saved.Where(x => CharacterNativeMagicKeys.IsManaged(x.Key)).ToArray();
            JsonNode? ordinaryCasting = null;
            if (magicRows.Length > 0)
            {
                if (magicRows.Length != 1 || magicRows[0].Key != CharacterOrdinaryCastingState.Key ||
                    magicRows[0].Kind != CharacterRulesInputKinds.StringFact ||
                    magicRows[0].TextValue is not string encoded ||
                    saved.Any(x => CharacterOrdinaryCastingState.IsLegacyOrdinary(x.Key)))
                    return Fail("managed-casting-state-conflict");
                var managed = CharacterOrdinaryCastingState.Decode(encoded);
                ordinaryCasting = projection["ordinaryCasting"];
                if (!NativeOrdinaryCastingPlanTranslator.MatchesProjection(managed, ordinaryCasting))
                    return Fail("managed-casting-rest-projection-unresolved");
            }
            else if (projection["ordinaryCasting"] is not null)
                return Fail("managed-casting-state-unavailable");
            if (saved.Any(x => CharacterNativeHealthKeys.IsLegacyDice(x.Key) ||
                CharacterNativeHealthKeys.IsLegacyTemporary(x.Key)))
                return Fail("health-migration-required");
            var balances = saved.Where(x => x.Kind == CharacterRulesInputKinds.Resource).ToArray();
            if (balances.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != balances.Length)
                return Fail("duplicate-resource");
            var current = balances.ToDictionary(x => x.Key, x => x.IntegerValue, StringComparer.Ordinal);
            var pools = new List<object>();
            var poolBalances = new Dictionary<Guid, (int Faces, int Remaining)>();
            foreach (var entitlement in entitlements)
            {
                if (!Guid.TryParseExact(Text(entitlement, "occurrenceId"), "D", out var id) ||
                    id == Guid.Empty || Text(entitlement, "occurrenceId") != id.ToString("D") ||
                    Text(entitlement, "sourceId") is not { Length: > 0 } ||
                    Int(entitlement, "faces") is not int faces || faces is < 1 or > 1000 ||
                    Int(entitlement, "maximum") is not int max || max is < 1 or > 1_000_000 ||
                    current.GetValueOrDefault(CharacterNativeHealthKeys.HitDie(id)) is not int remaining ||
                    remaining < 0 || remaining > max ||
                    !poolBalances.TryAdd(id, (faces, remaining)))
                    return Fail("hit-die-pool-uninitialized-or-invalid");
                pools.Add(new { entitlement = entitlement!.DeepClone(), remaining });
            }
            if (balances.Count(x => x.Key.StartsWith(CharacterNativeHealthKeys.HitDiePrefix, StringComparison.Ordinal)) != pools.Count)
                return Fail("unmatched-hit-die-pool");
            var grants = saved.Where(x => x.Kind == CharacterRulesInputKinds.StringFact &&
                x.Key == CharacterNativeHealthKeys.TemporaryGrant).ToArray();
            var temp = current.GetValueOrDefault(CharacterNativeHealthKeys.TemporaryHitPoints);
            object? temporary = null;
            if (temp is > 0 && grants.Length == 1 && grants[0].TextValue is { Length: > 0 and <= 160 } grant)
                temporary = new { grantId = grant, remaining = temp };
            else if (grants.Length != 0 || temp is not (null or 0))
                return Fail("temporary-hp-unresolved");
            var health = JsonSerializer.SerializeToElement(new {
                ownerId = state.CharacterId.ToString("D"), revision,
                maximumHitPoints = maximum, currentHitPoints = state.CurrentHitPoints,
                temporaryHitPoints = temporary, dead = false, stableAtZero = false, hitDice = pools
            }, Wire);
            return new(new(health, ordinaryCasting?.DeepClone(), poolBalances));
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or ArgumentException)
        { return Fail("invalid-native-health-projection"); }
    }
    private static string? Text(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    private static int? Int(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
}
