using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record NativeManualHealthDeclaration(Guid EventId, int ExpectedCurrentHitPoints,
    string Operation, int Amount, bool Critical = false);

public sealed record NativeManualHealthCommit(CharacterStateResult? Result = null, string? Error = null,
    bool Conflict = false);

/// <summary>Only the owner's adjudicated health operation crosses the browser boundary.
/// Core calculates the adjustment; the Sheet commits exact before-values and
/// the event together through the existing verified batch.</summary>
public sealed class NativeManualHealthService(CharacterStateService states,
    CharacterPresentationService presentation, INativeRulesCoreGateway core)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private sealed record Temp(string GrantId, int Remaining);

    public async Task<NativeManualHealthCommit> AdjustAsync(Guid id, NativeManualHealthDeclaration declaration,
        CancellationToken token)
    {
        var stabilize = declaration.Operation == "stabilize";
        if (declaration.EventId == Guid.Empty ||
            declaration.Operation is not ("damage" or "heal" or "stabilize") ||
            (stabilize ? declaration.Amount != 0 : declaration.Amount is <= 0 or > 1_000_000) ||
            declaration.Critical && declaration.Operation != "damage")
            return new(Error: "Enter a valid adjudicated health adjustment.");
        var saved = await states.GetAsync(id, token);
        if (saved.Status != CharacterStateAccessStatus.Ready || saved.View is not { ReadOnly: false } state)
            return new(Result: saved);
        if (state.CurrentHitPoints != declaration.ExpectedCurrentHitPoints || state.MutationRevision is not (>= 0 and < long.MaxValue - 2))
            return new(Error: "Health changed. Review the current value and try again.", Conflict: true);
        if (state.CurrentHitPoints is not int hp || hp < 0)
            return new(Error: "Use Set Current HP to correct the saved value before recording native damage or healing.");

        var projected = await presentation.GetAsync(id, token);
        if (projected.RestPrimary is not { } primary || primary.CharacterId != id ||
            primary.CharacterRevision != state.MutationRevision ||
            primary.Projection["values"]?["hit-points.maximum"] is not JsonObject maxNode ||
            maxNode["status"]?.GetValue<string>() != "resolved" ||
            maxNode["value"]?.GetValue<int>() is not (>= 1 and <= 1_000_000) ||
            maxNode["value"]!.GetValue<int>() < hp)
            return new(Error: "Native maximum HP could not be verified. Check the character’s health setup.");
        var maximum = maxNode["value"]!.GetValue<int>();
        var revision = state.MutationRevision.Value;
        var inputs = state.RulesInputs ?? [];
        var nativeTemp = inputs.Where(i => i.Key == CharacterNativeHealthKeys.TemporaryHitPoints).ToArray();
        var tempGrants = inputs.Where(i => i.Key == CharacterNativeHealthKeys.TemporaryGrant).ToArray();
        if (inputs.Any(i => CharacterNativeHealthKeys.IsLegacyTemporary(i.Key)) ||
            nativeTemp.Length > 1 || tempGrants.Length > 1 ||
            nativeTemp.Any(i => i.Kind != CharacterRulesInputKinds.Resource || i.IntegerValue is not (>= 0 and <= 1_000_000)) ||
            tempGrants.Any(i => i.Kind != CharacterRulesInputKinds.StringFact ||
                i.TextValue is not { Length: > 0 and <= 160 }))
            return new(Error: "Temporary HP could not be verified. Review the saved grant before adjusting health.");
        var temp = nativeTemp.SingleOrDefault()?.IntegerValue ?? 0;
        var grant = tempGrants.SingleOrDefault()?.TextValue;
        if ((temp > 0) != (grant is not null))
            return new(Error: "Temporary HP is missing its active grant.");
        var successes = state.DeathSaves.Successes;
        var failures = state.DeathSaves.Failures;
        var stable = hp == 0 && successes == 3 && failures < 3;
        var dead = hp == 0 && failures == 3;
        if (stabilize && (hp != 0 || dead || stable))
            return new(Error: "Only a living, unstable character at 0 HP can be stabilized.");
        var before = new
        {
            ownerId = id.ToString("D"), revision, maximumHitPoints = maximum, currentHitPoints = hp,
            temporaryHitPoints = grant is null ? null : new Temp(grant, temp), dead, stableAtZero = stable,
            // Manual counters encode stability as three successes; Core
            // instead stores stability independently and clears the counters.
            deathSaveSuccesses = hp > 0 || stable || dead ? 0 : successes,
            deathSaveFailures = hp > 0 || stable ? 0 : failures,
            hitDice = Array.Empty<object>()
        };
        try
        {
            var request = JsonSerializer.SerializeToElement(new
            {
                characterId = id, characterRevision = revision, rulesetId = "first-party-001",
                fingerprint = primary.Fingerprint, eventId = declaration.EventId,
                declaration.Operation, declaration.Amount, declaration.Critical, before
            }, Wire);
            var response = await core.PlanNativeManualHealthAsync(request, token);
            if (response["error"]?.GetValue<string>() is { } error) return new(Error: error);
            var old = response["previousHealth"];
            var result = response["result"];
            var next = result?["state"];
            if (response["contractVersion"]?.GetValue<int>() != 1 ||
                response["rulesetId"]?.GetValue<string>() != "first-party-001" ||
                response["fingerprint"]?.GetValue<string>() != primary.Fingerprint ||
                response["characterId"]?.GetValue<Guid>() != id ||
                response["eventId"]?.GetValue<Guid>() != declaration.EventId ||
                response["characterRevision"]?.GetValue<long>() != revision ||
                !JsonNode.DeepEquals(old, JsonSerializer.SerializeToNode(before, Wire)) ||
                result?["status"]?.GetValue<string>() != "resolved" ||
                next?["ownerId"]?.GetValue<string>() != id.ToString("D") ||
                next["revision"]?.GetValue<long>() != revision + 1 ||
                next["maximumHitPoints"]?.GetValue<int>() != maximum ||
                next["currentHitPoints"]?.GetValue<int>() is not int newHp || newHp < 0 || newHp > maximum ||
                next["stableAtZero"]?.GetValue<bool>() is not bool newStable ||
                next["dead"]?.GetValue<bool>() is not bool newDead ||
                next["deathSaveSuccesses"]?.GetValue<int>() is not (>= 0 and <= 2) ||
                next["deathSaveFailures"]?.GetValue<int>() is not (>= 0 and <= 3) ||
                next["hitDice"] is not JsonArray { Count: 0 })
                return new(Error: "Rules Core did not return a matching health adjustment.");
            var nextTemp = next["temporaryHitPoints"]?.Deserialize<Temp>(Wire);
            if (nextTemp is not null && (grant is null || nextTemp.GrantId != grant ||
                    nextTemp.Remaining <= 0 || nextTemp.Remaining > temp) ||
                declaration.Operation == "heal" && (newHp < hp || nextTemp != before.temporaryHitPoints) ||
                declaration.Operation == "damage" && newHp > hp ||
                stabilize && (!newStable || newDead || newHp != hp || nextTemp != before.temporaryHitPoints ||
                    next["deathSaveSuccesses"]!.GetValue<int>() != 0 || next["deathSaveFailures"]!.GetValue<int>() != 0) ||
                newStable && (newDead || newHp != 0) || newDead && newHp != 0)
                return new(Error: "Rules Core returned an incompatible health adjustment.");

            List<CharacterHealthInputChange> health = [];
            if (grant is not null && nextTemp?.Remaining != temp)
            {
                health.Add(new(CharacterNativeHealthKeys.TemporaryHitPoints, new(temp), new(nextTemp?.Remaining ?? 0)));
                if (nextTemp is null)
                    health.Add(new(CharacterNativeHealthKeys.TemporaryGrant, new(TextValue: grant), null));
            }
            return new(await states.CommitVerifiedIntegerBatchAsync(id, new(revision, [declaration.EventId.ToString("D")],
                [
                    Set(CharacterIntegerStateMutationTarget.CurrentHitPoints, hp, newHp),
                    Set(CharacterIntegerStateMutationTarget.DeathSaveSuccesses, successes,
                        newStable ? 3 : next["deathSaveSuccesses"]!.GetValue<int>()),
                    Set(CharacterIntegerStateMutationTarget.DeathSaveFailures, failures,
                        newDead ? 3 : next["deathSaveFailures"]!.GetValue<int>())
                ], health, ExpectedOriginRevision: primary.OriginRevision), token));
        }
        catch (RulesCoreGatewayException)
        {
            return new(Error: "Rules Core could not plan the adjustment. No health changed.");
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or FormatException or ArgumentException)
        {
            return new(Error: "Health changed or could not be recorded. Review the saved state before trying again.", Conflict: true);
        }
    }

    private static CharacterIntegerStateMutation Set(CharacterIntegerStateMutationTarget target, int previous, int next) =>
        new(target, CharacterIntegerStateMutationOperation.Set, next, ExpectedValue: previous);
}
