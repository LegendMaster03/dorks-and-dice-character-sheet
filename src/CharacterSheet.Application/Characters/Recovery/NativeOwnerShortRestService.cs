using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Server-owned Short Rest policy; the client never selects its healing floor.</summary>
public sealed record NativeOwnerShortRestPolicy(bool Enabled, int? MinimumDieHealing)
{
    public static NativeOwnerShortRestPolicy FirstParty(string? configuredAvailability) =>
        new(configuredAvailability is null ||
            string.Equals(configuredAvailability, "true", StringComparison.OrdinalIgnoreCase), 1);
}

/// <summary>Table-adjudicated facts and die rolls only, never an HP amount,
/// modifier, current balance, resource maximum or signed snapshot.</summary>
public sealed record NativeOwnerShortRestDeclaration(Guid EventId,
    bool CompletedQualifyingRest, bool OrdinaryHealingEligible,
    bool NoAdditionalRecoveryEffects, IReadOnlyList<NativeOwnerHitDieRoll>? HitDice,
    long? ExpectedRevision = null);
public sealed record NativeOwnerLongRestDeclaration(Guid EventId, long ExpectedRevision,
    bool CompletedQualifyingRest, bool NoAdditionalRecoveryEffects);
public sealed record NativeOwnerHitDieRoll(Guid OccurrenceId, int Roll);

public sealed record VerifiedNativeRestPrimarySnapshot(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string Fingerprint, JsonNode Projection);

public sealed record NativeOwnerShortRestPreparation(VerifiedCompletedRestSnapshot? Completed = null,
    string? Reason = null, string? SetupResourceKey = null);

public sealed record NativeOwnerRestPool(Guid OccurrenceId, int Faces, int Remaining);
public sealed record NativeOwnerShortRestAvailability(string Status, string? Reason = null, long? Revision = null,
    IReadOnlyList<NativeOwnerRestPool>? Pools = null, IReadOnlyList<NativeHitDiceSetupPool>? SetupPools = null,
    string? SetupResourceKey = null);

public sealed class NativeOwnerShortRestService(CharacterStateService states,
    CharacterPresentationService presentation, ICharacterInnateSpellLedgerStore innateLedgers,
    NativeCharacterRestService rest, NativeOwnerShortRestPolicy policy)
{
    public Task<NativeOwnerShortRestAvailability> InspectAsync(Guid characterId,
        CancellationToken cancellationToken = default) => InspectAsync(characterId, false, cancellationToken);

    public Task<NativeOwnerShortRestAvailability> InspectLongAsync(Guid characterId,
        CancellationToken cancellationToken = default) => InspectAsync(characterId, true, cancellationToken);

    private async Task<NativeOwnerShortRestAvailability> InspectAsync(Guid characterId,
        bool isLong, CancellationToken cancellationToken)
    {
        var name = isLong ? "Long Rest" : "Short Rest";
        var stateResult = await states.GetAsync(characterId, cancellationToken);
        if (stateResult.Status != CharacterStateAccessStatus.Ready ||
            stateResult.View is not { ReadOnly: false } state)
            return new("character-unavailable");
        if (!isLong && (!policy.Enabled || policy.MinimumDieHealing is not (0 or 1)))
            return new("unavailable", "The table’s Short Rest recovery policy is not enabled.");
        if (isLong && !await rest.HasNativeLongRestPolicyAsync(cancellationToken))
            return new("unavailable", "The deployed Rules Core does not yet support full Long Rest recovery.");
        if (await innateLedgers.GetAsync(characterId, cancellationToken) is not null)
            return new("unavailable", name + " recovery for a separate innate spell ledger is not supported.");
        var projected = await presentation.GetAsync(characterId, cancellationToken);
        if (projected.RestPrimary is not { } primary)
            return new("unavailable", "Complete the character’s health and class setup before recording a " + name + ".");
        var health = NativeVerifiedHealthSnapshotBuilder.Prepare(state, primary);
        if (health.Snapshot is not { } snapshot)
        {
            var setup = NativeHitDiceSetup.Inspect(state, primary);
            if (state.CurrentHitPoints is > 0 && setup.Count > 0)
                return new("hit-dice-setup", Revision: state.MutationRevision, SetupPools: setup);
            return new("unavailable", state.CurrentHitPoints is null
                ? "Set current Hit Points before recording a " + name + "."
                : health.Reason == "hit-die-pool-uninitialized-or-invalid"
                    ? "Set up the character’s Hit Dice before recording a " + name + "."
                    : "Current health and Hit Dice could not be verified for this rest.");
        }
        var check = isLong
            ? NativeOwnerShortRestPreparationBuilder.PrepareLong(state, primary,
                new(Guid.NewGuid(), state.MutationRevision!.Value, true, true))
            : NativeOwnerShortRestPreparationBuilder.Prepare(state, primary,
                new(Guid.NewGuid(), true, true, true, [], state.MutationRevision), policy);
        if (check.Completed is null)
            return new("unavailable", "One or more recovery resources could not be verified for this rest.",
                SetupResourceKey: check.SetupResourceKey);
        return new("ready", Revision: state.MutationRevision, Pools: snapshot.PoolBalances
            .Select(entry => new NativeOwnerRestPool(entry.Key, entry.Value.Faces, entry.Value.Remaining)).ToArray());
    }

    public async Task<NativeCharacterRestCommitResult> SetupHitDiceAsync(Guid characterId,
        NativeHitDiceSetupDeclaration declaration, CancellationToken cancellationToken = default)
    {
        var existing = await states.GetAsync(characterId, cancellationToken);
        if (existing.Status != CharacterStateAccessStatus.Ready || existing.View is not { ReadOnly: false } state)
            return new("character-unavailable");
        if (declaration is null || state.MutationRevision != declaration.ExpectedRevision)
            return new("conflict", Reason: "Character state changed. Open the rest to review Hit Dice again.");
        var projected = await presentation.GetAsync(characterId, cancellationToken);
        if (projected.Status != CharacterPresentationAccessStatus.Ready || projected.RestPrimary is not { } primary ||
            NativeHitDiceSetup.Plan(state, primary, declaration) is not { } batch)
            return new("invalid-declaration");
        try
        {
            var committed = await states.CommitVerifiedIntegerBatchAsync(characterId, batch, cancellationToken);
            return committed.Status == CharacterStateAccessStatus.Ready && committed.View is not null
                ? new("committed", committed.View) : new("character-unavailable");
        }
        catch (InvalidOperationException)
        {
            return new("conflict", Reason: "Character state changed. Open the rest to review Hit Dice again.");
        }
    }

    public Task<NativeCharacterRestCommitResult> ResolveAsync(Guid characterId,
        NativeOwnerShortRestDeclaration declaration, CancellationToken cancellationToken = default)
    {
        if (!policy.Enabled || policy.MinimumDieHealing is not (0 or 1))
            return Task.FromResult(new NativeCharacterRestCommitResult("rest-policy-unavailable"));
        if (!NativeOwnerShortRestPreparationBuilder.ValidDeclaration(declaration))
            return Task.FromResult(new NativeCharacterRestCommitResult("invalid-declaration"));
        return ResolveAsync(characterId, declaration.ExpectedRevision, (state, primary) =>
            NativeOwnerShortRestPreparationBuilder.Prepare(state, primary, declaration, policy), cancellationToken);
    }

    public Task<NativeCharacterRestCommitResult> ResolveLongAsync(Guid characterId,
        NativeOwnerLongRestDeclaration declaration, CancellationToken cancellationToken = default)
    {
        if (!NativeOwnerShortRestPreparationBuilder.ValidLongDeclaration(declaration))
            return Task.FromResult(new NativeCharacterRestCommitResult("invalid-declaration"));
        return ResolveAsync(characterId, declaration.ExpectedRevision, (state, primary) =>
            NativeOwnerShortRestPreparationBuilder.PrepareLong(state, primary, declaration), cancellationToken);
    }

    private async Task<NativeCharacterRestCommitResult> ResolveAsync(Guid characterId, long? expectedRevision,
        Func<CharacterStateView, VerifiedNativeRestPrimarySnapshot, NativeOwnerShortRestPreparation> prepare,
        CancellationToken cancellationToken)
    {
        var stateResult = await states.GetAsync(characterId, cancellationToken);
        if (stateResult.Status != CharacterStateAccessStatus.Ready ||
            stateResult.View is not { ReadOnly: false } state)
            return new("character-unavailable");
        if (expectedRevision is long revision && state.MutationRevision != revision)
            return new("conflict", Reason: "Character state changed. Review the rest again.");
        if (await innateLedgers.GetAsync(characterId, cancellationToken) is not null)
            return new("separate-ledger-unresolved");
        var projected = await presentation.GetAsync(characterId, cancellationToken);
        if (projected.Status != CharacterPresentationAccessStatus.Ready || projected.RestPrimary is not { } primary)
            return new("health-projection-unresolved");
        var prepared = prepare(state, primary);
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

    public const string LongRestPolicyId = "native-long-rest-full-hp-half-hit-dice";

    public static bool ValidLongDeclaration(NativeOwnerLongRestDeclaration? declaration) =>
        declaration is { CompletedQualifyingRest: true, NoAdditionalRecoveryEffects: true,
            ExpectedRevision: >= 0 and < long.MaxValue } && declaration.EventId != Guid.Empty;

    public static NativeOwnerShortRestPreparation PrepareLong(CharacterStateView state,
        VerifiedNativeRestPrimarySnapshot primary, NativeOwnerLongRestDeclaration declaration) =>
        ValidLongDeclaration(declaration)
            ? Prepare(state, primary, new(declaration.EventId, true, true, true, [],
                declaration.ExpectedRevision), new(true, 0), isLong: true)
            : new(Reason: "rest-policy-or-declaration-unresolved");

    public static NativeOwnerShortRestPreparation Prepare(CharacterStateView state,
        VerifiedNativeRestPrimarySnapshot primary, NativeOwnerShortRestDeclaration declaration,
        NativeOwnerShortRestPolicy policy) => Prepare(state, primary, declaration, policy, isLong: false);

    private static NativeOwnerShortRestPreparation Prepare(CharacterStateView state,
        VerifiedNativeRestPrimarySnapshot primary, NativeOwnerShortRestDeclaration declaration,
        NativeOwnerShortRestPolicy policy, bool isLong)
    {
        NativeOwnerShortRestPreparation Fail(string reason) => new(Reason: reason);
        if (!policy.Enabled || policy.MinimumDieHealing is not (0 or 1) || !ValidDeclaration(declaration))
            return Fail("rest-policy-or-declaration-unresolved");
        if (declaration.ExpectedRevision is long revisionExpected && revisionExpected != primary.CharacterRevision)
            return Fail("stale-declaration");
        var health = NativeVerifiedHealthSnapshotBuilder.Prepare(state, primary);
        if (health.Snapshot is not { } verified) return Fail(health.Reason ?? "health-snapshot-unresolved");
        var projection = primary.Projection;
        var revision = primary.CharacterRevision;
        var fingerprint = primary.Fingerprint;
        try
        {
            if ((!isLong && declaration.HitDice!.Count > 0 &&
                (Text(projection["values"]?["ability.constitution.modifier"], "status") != "resolved" ||
                 Int(projection["values"]?["ability.constitution.modifier"], "value") is null)) ||
                projection["resources"] is not JsonArray { Count: <= 200 } ordinary)
                return Fail("native-health-projection-unresolved");
            var ordinaryCasting = verified.OrdinaryCasting;
            var balances = (state.RulesInputs ?? []).Where(x => x.Kind == CharacterRulesInputKinds.Resource).ToArray();
            var current = balances.ToDictionary(x => x.Key, x => x.IntegerValue, StringComparer.Ordinal);
            var poolBalances = verified.PoolBalances.ToDictionary(x => x.Key, x => x.Value);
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
                    !seen.Add(key) || Int(resource, "maximum") is not int max || max < 0)
                    return Fail("resource-balance-unresolved");
                var projectedAmount = Int(resource, "current");
                if (!current.ContainsKey(key) && resource?["current"] is null && max > 0)
                    return new(Reason: "resource-balance-not-recorded", SetupResourceKey: key);
                if (projectedAmount is not int amount || amount < 0 || amount > max ||
                    current.GetValueOrDefault(key) != amount)
                    return Fail("resource-balance-unresolved");
            }
            // Unprojected resources cannot silently be omitted from recovery.
            if (balances.Any(x => !CharacterNativeHealthKeys.IsManaged(x.Key) && !seen.Contains(x.Key)))
                return Fail("other-resource-recovery-unresolved");
            var context = JsonSerializer.SerializeToElement(new
            {
                restEventId, rest = isLong ? 1 : 0,
                health = verified.Health,
                character = projection,
                ordinaryCasting
            }, Wire);
            var command = JsonSerializer.SerializeToElement(new
            {
                expectedRevision = revision,
                policy = new { ruleId = isLong ? LongRestPolicyId : "table-adjudicated-short-rest",
                    minimumDieHealing = policy.MinimumDieHealing, restoreFullHitPoints = isLong,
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
