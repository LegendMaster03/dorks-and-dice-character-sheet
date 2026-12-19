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
    bool NoAdditionalRecoveryEffects, IReadOnlyList<NativeOwnerHitDieRoll>? HitDice,
    long? ExpectedRevision = null);
public sealed record NativeOwnerHitDieRoll(Guid OccurrenceId, int Roll);

public sealed record VerifiedNativeRestPrimarySnapshot(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string Fingerprint, JsonNode Projection);

public sealed record NativeOwnerShortRestPreparation(VerifiedCompletedRestSnapshot? Completed = null,
    string? Reason = null);

public sealed record NativeOwnerRestPool(Guid OccurrenceId, int Faces, int Remaining);
public sealed record NativeOwnerShortRestAvailability(string Status, string? Reason = null, long? Revision = null,
    IReadOnlyList<NativeOwnerRestPool>? Pools = null);

public sealed class NativeOwnerShortRestService(CharacterStateService states,
    CharacterPresentationService presentation, ICharacterInnateSpellLedgerStore innateLedgers,
    NativeCharacterRestService rest, NativeOwnerShortRestPolicy policy)
{
    public async Task<NativeOwnerShortRestAvailability> InspectAsync(Guid characterId,
        CancellationToken cancellationToken = default)
    {
        var stateResult = await states.GetAsync(characterId, cancellationToken);
        if (stateResult.Status != CharacterStateAccessStatus.Ready ||
            stateResult.View is not { ReadOnly: false } state)
            return new("character-unavailable");
        if (!policy.Enabled || policy.MinimumDieHealing is not (0 or 1))
            return new("unavailable", "The table’s Short Rest recovery policy is not enabled.");
        if (await innateLedgers.GetAsync(characterId, cancellationToken) is not null)
            return new("unavailable", "Short Rest recovery for a separate innate spell ledger is not supported.");
        var projected = await presentation.GetAsync(characterId, cancellationToken);
        if (projected.RestPrimary is not { } primary)
            return new("unavailable", "Complete the character’s health and class setup before recording a Short Rest.");
        var health = NativeVerifiedHealthSnapshotBuilder.Prepare(state, primary);
        if (health.Snapshot is not { } snapshot)
            return new("unavailable", state.CurrentHitPoints is null
                ? "Set current Hit Points before recording a Short Rest."
                : "Current health and Hit Dice could not be verified for this rest.");
        var check = NativeOwnerShortRestPreparationBuilder.Prepare(state, primary,
            new(Guid.NewGuid(), true, true, true, [], state.MutationRevision), policy);
        if (check.Completed is null)
            return new("unavailable", "One or more recovery resources could not be verified for this rest.");
        return new("ready", Revision: state.MutationRevision, Pools: snapshot.PoolBalances
            .Select(entry => new NativeOwnerRestPool(entry.Key, entry.Value.Faces, entry.Value.Remaining)).ToArray());
    }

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
        if (declaration.ExpectedRevision is long revision && state.MutationRevision != revision)
            return new("conflict", Reason: "Character state changed. Review the rest again.");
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
        if (declaration.ExpectedRevision is long revisionExpected && revisionExpected != primary.CharacterRevision)
            return Fail("stale-declaration");
        var health = NativeVerifiedHealthSnapshotBuilder.Prepare(state, primary);
        if (health.Snapshot is not { } verified) return Fail(health.Reason ?? "health-snapshot-unresolved");
        var projection = primary.Projection;
        var revision = primary.CharacterRevision;
        var fingerprint = primary.Fingerprint;
        try
        {
            if (Text(projection["values"]?["ability.constitution.modifier"], "status") != "resolved" ||
                Int(projection["values"]?["ability.constitution.modifier"], "value") is null ||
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
                health = verified.Health,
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
