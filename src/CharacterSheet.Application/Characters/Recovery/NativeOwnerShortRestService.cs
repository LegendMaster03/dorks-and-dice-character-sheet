using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Explicit server policy; no global default healing rule.</summary>
public sealed record NativeOwnerShortRestPolicy(bool Enabled, int? MinimumDieHealing);

/// <summary>Table-adjudicated facts and die rolls only, never an HP amount,
/// modifier, current balance, resource maximum or signed snapshot.</summary>
public sealed record NativeOwnerShortRestDeclaration(Guid EventId,
    bool CompletedQualifyingRest, bool OrdinaryHealingEligible,
    bool NoAdditionalRecoveryEffects, IReadOnlyList<NativeOwnerHitDieRoll>? HitDice);
public sealed record NativeOwnerHitDieRoll(Guid OccurrenceId, int Roll);

public sealed record VerifiedNativeRestPrimarySnapshot(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string Fingerprint, JsonNode Projection);

public sealed record NativeOwnerShortRestPreparation(VerifiedCompletedRestSnapshot? Completed = null,
    string? Reason = null);

public sealed class NativeOwnerShortRestService(CharacterStateService states,
    CharacterPresentationService presentation, ICharacterInnateSpellLedgerStore innateLedgers,
    NativeCharacterRestService rest, NativeOwnerShortRestPolicy policy)
{
    public async Task<NativeCharacterRestCommitResult> ResolveAsync(Guid characterId,
        NativeOwnerShortRestDeclaration declaration, CancellationToken cancellationToken = default)
    {
        if (!policy.Enabled || policy.MinimumDieHealing is not (0 or 1))
            return new("rest-policy-unavailable");
        if (!NativeOwnerShortRestPreparationBuilder.ValidDeclaration(declaration))
            return new("invalid-declaration");
        var stateResult = await states.GetAsync(characterId, cancellationToken);
        if (stateResult.Status != CharacterStateAccessStatus.Ready ||
            stateResult.View is not { ReadOnly: false } state)
            return new("character-unavailable");
        if (await innateLedgers.GetAsync(characterId, cancellationToken) is not null)
            return new("separate-ledger-unresolved");
        var projected = await presentation.GetAsync(characterId, cancellationToken);
        if (projected.Status != CharacterPresentationAccessStatus.Ready || projected.RestPrimary is not { } primary)
            return new("health-projection-unresolved");
        var prepared = NativeOwnerShortRestPreparationBuilder.Prepare(state, primary, declaration, policy);
        return prepared.Completed is { } completed
            ? await rest.CommitCompletedAsync(characterId, completed, cancellationToken)
            : new("unresolved", Reason: prepared.Reason);
    }
}

/// <summary>Prepare evidence from independently loaded state and explicit
/// table declarations. Rules Core performs the healing/recovery arithmetic.</summary>
public static class NativeOwnerShortRestPreparationBuilder
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public static bool ValidDeclaration(NativeOwnerShortRestDeclaration? declaration) =>
        declaration is not null && declaration.EventId != Guid.Empty &&
        declaration.CompletedQualifyingRest && declaration.OrdinaryHealingEligible &&
        declaration.NoAdditionalRecoveryEffects &&
        declaration.HitDice is { Count: <= 1000 } dice &&
        dice.All(x => x is not null && x.OccurrenceId != Guid.Empty && x.Roll is >= 1 and <= 1000);

    public static NativeOwnerShortRestPreparation Prepare(CharacterStateView state,
        VerifiedNativeRestPrimarySnapshot primary, NativeOwnerShortRestDeclaration declaration,
        NativeOwnerShortRestPolicy policy)
    {
        NativeOwnerShortRestPreparation Fail(string reason) => new(Reason: reason);
        if (!policy.Enabled || policy.MinimumDieHealing is not (0 or 1) || !ValidDeclaration(declaration))
            return Fail("rest-policy-or-declaration-unresolved");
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
                Text(values["ability.constitution.modifier"], "status") != "resolved" ||
                Int(values["ability.constitution.modifier"], "value") is null ||
                Text(projection["hitDieEntitlements"], "status") != "resolved" ||
                projection["hitDieEntitlements"]?["pools"] is not JsonArray { Count: >= 1 and <= 100 } entitlements ||
                projection["resources"] is not JsonArray { Count: <= 200 } ordinary)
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
            var restEventId = "rest:" + declaration.EventId.ToString("D");
            var spends = new List<object>();
            foreach (var die in declaration.HitDice!)
            {
                if (!poolBalances.TryGetValue(die.OccurrenceId, out var p) ||
                    die.Roll > p.Faces || p.Remaining <= 0)
                    return Fail("hit-die-spend-invalid");
                poolBalances[die.OccurrenceId] = (p.Faces, p.Remaining - 1);
                spends.Add(new { eventId = restEventId + ":die:" + spends.Count,
                    poolOccurrenceId = die.OccurrenceId.ToString("D"), roll = die.Roll });
            }
            var grants = saved.Where(x => x.Kind == CharacterRulesInputKinds.StringFact &&
                x.Key == CharacterNativeHealthKeys.TemporaryGrant).ToArray();
            var temp = current.GetValueOrDefault(CharacterNativeHealthKeys.TemporaryHitPoints);
            object? temporary = null;
            if (temp is > 0 && grants.Length == 1 && grants[0].TextValue is { Length: > 0 and <= 160 } grant)
                temporary = new { grantId = grant, remaining = temp };
            else if (grants.Length != 0 || temp is not (null or 0))
                return Fail("temporary-hp-unresolved");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var resource in ordinary)
            {
                if (ordinaryCasting is not null &&
                    CharacterOrdinaryCastingState.IsLegacyOrdinary(Text(resource, "id")))
                    continue;
                if (Text(resource, "id") is not { Length: > 0 and <= 160 } key ||
                    !key.StartsWith("resource.", StringComparison.Ordinal) ||
                    CharacterNativeHealthKeys.IsManaged(key) ||
                    CharacterNativeHealthKeys.IsLegacyDice(key) || CharacterNativeHealthKeys.IsLegacyTemporary(key) ||
                    !seen.Add(key) || Int(resource, "current") is not int amount ||
                    Int(resource, "maximum") is not int max || amount < 0 || amount > max ||
                    current.GetValueOrDefault(key) != amount)
                    return Fail("resource-balance-unresolved");
            }
            // Unprojected resources cannot silently be omitted from recovery.
            if (balances.Any(x => !CharacterNativeHealthKeys.IsManaged(x.Key) && !seen.Contains(x.Key)))
                return Fail("other-resource-recovery-unresolved");
            var context = JsonSerializer.SerializeToElement(new
            {
                restEventId, rest = 0,
                health = new
                {
                    ownerId = state.CharacterId.ToString("D"), revision,
                    maximumHitPoints = maximum, currentHitPoints = state.CurrentHitPoints,
                    temporaryHitPoints = temporary, dead = false, stableAtZero = false,
                    hitDice = pools
                },
                character = projection,
                ordinaryCasting
            }, Wire);
            var command = JsonSerializer.SerializeToElement(new
            {
                expectedRevision = revision,
                policy = new { ruleId = "table-adjudicated-short-rest",
                    minimumDieHealing = policy.MinimumDieHealing, restoreFullHitPoints = false,
                    recoverHitDice = Array.Empty<object>() },
                hitDieSpends = spends, healingContributions = Array.Empty<object>()
            }, Wire);
            return new(new(restEventId, revision, "first-party-001", fingerprint, context, command,
                primary.OriginRevision, RequireNoInnateSpellLedger: true));
        }
        catch (InvalidOperationException) { return Fail("invalid-native-health-projection"); }
        catch (JsonException) { return Fail("invalid-native-health-projection"); }
        catch (ArgumentException) { return Fail("invalid-native-health-projection"); }
    }

    private static string? Text(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    private static int? Int(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
}
