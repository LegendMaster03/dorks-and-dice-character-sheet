using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record NativeCharacterRestCommitResult(string Status, CharacterStateView? State = null,
    string? Reason = null);

/// <summary>
/// Server-side consumer of an independently authorized Rules Core rest plan.
/// The caller identifies an existing completed rest event; no amounts or
/// current state are accepted from the client. No public route is registered.
/// </summary>
public sealed class NativeCharacterRestService(CharacterStateService states, INativeRulesCoreGateway core,
    ICharacterStateStore? store = null, INativeRestMagicComposer? magic = null)
{
    private static bool SupportsNativeLongRest(JsonNode metadata) =>
        metadata["capabilities"]?["nativeLongRestPolicy"]?.GetValue<string>() ==
            NativeOwnerShortRestPreparationBuilder.LongRestPolicyId;

    public async Task<bool> HasNativeLongRestPolicyAsync(CancellationToken cancellationToken = default)
    {
        try { return SupportsNativeLongRest(await core.GetNativeRulesetAsync(cancellationToken)); }
        catch (Exception e) when (e is RulesCoreGatewayException or JsonException or InvalidOperationException or NotSupportedException)
        { return false; }
    }

    public Task<NativeCharacterRestCommitResult> CommitAsync(Guid characterId,
        string restEventId, CancellationToken cancellationToken = default) =>
        CommitCoreAsync(characterId, restEventId, null, cancellationToken);

    // Only an existing trusted server event producer calls this overload.
    // No endpoint binds a completed evidence snapshot from browser JSON.
    public Task<NativeCharacterRestCommitResult> CommitCompletedAsync(Guid characterId,
        VerifiedCompletedRestSnapshot completed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(completed);
        return CommitCoreAsync(characterId, completed.RestEventId, completed, cancellationToken);
    }

    private async Task<NativeCharacterRestCommitResult> CommitCoreAsync(Guid characterId,
        string restEventId, VerifiedCompletedRestSnapshot? completed, CancellationToken cancellationToken)
    {
        if (characterId == Guid.Empty || string.IsNullOrWhiteSpace(restEventId) ||
            restEventId.Length > 160 || restEventId != restEventId.Trim() || restEventId.Any(char.IsControl))
            return new("invalid-request");
        var saved = await states.GetAsync(characterId, cancellationToken);
        if (saved.Status != CharacterStateAccessStatus.Ready || saved.View is not { ReadOnly: false } state ||
            state.MutationRevision is not >= 0)
            return new("character-unavailable", Reason: saved.Status.ToString());
        try
        {
            var metadata = await core.GetNativeRulesetAsync(cancellationToken);
            if (metadata["contractVersion"]?.GetValue<int>() != 1 ||
                metadata["capabilities"]?["verifiedRestPlanning"]?.GetValue<string>() != "host-authority-required" ||
                metadata["rulesetId"]?.GetValue<string>() != "first-party-001" ||
                metadata["fingerprint"]?.GetValue<string>() is not { Length: 64 } fingerprint ||
                !fingerprint.All(c => char.IsAsciiHexDigitLower(c)))
                return new("native-rest-unavailable");
            if (completed is null || store is null || completed.CharacterRevision != state.MutationRevision.Value ||
                completed.Fingerprint != fingerprint || completed.RulesetId != "first-party-001")
                return new("rest-evidence-unavailable");
            // An older Core would accept the explicit full HP flag but lacks the
            // native Hit Dice rule. Do not commit a partial Long Rest in that case.
            if (completed.Context.TryGetProperty("rest", out var restKind) && restKind.GetInt32() == 1 &&
                completed.Command.TryGetProperty("policy", out var restPolicy) &&
                restPolicy.TryGetProperty("ruleId", out var ruleId) &&
                ruleId.GetString() == NativeOwnerShortRestPreparationBuilder.LongRestPolicyId &&
                !SupportsNativeLongRest(metadata))
                return new("native-rest-unavailable", Reason: "Rules Core does not support the native Long Rest policy.");
            var root = await store.GetAsync(characterId, cancellationToken);
            if (root is null || !MatchesSavedState(root, completed))
                return new("rest-evidence-unavailable");
            var request = JsonSerializer.SerializeToElement(new
            {
                characterId, characterRevision = state.MutationRevision.Value,
                rulesetId = "first-party-001", fingerprint, restEventId,
                context = completed.Context, command = completed.Command
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var response = await core.PlanVerifiedNativeRestAsync(request, cancellationToken);
            var translated = NativeCharacterRestPlanTranslator.Translate(state, fingerprint, restEventId, response);
            if (translated.Batch is not { } batch)
                return new("unresolved", Reason: translated.Reason);
            if (completed is not null)
                batch = batch with { ExpectedOriginRevision = completed.ExpectedOriginRevision,
                    RequireNoInnateSpellLedger = completed.RequireNoInnateSpellLedger };
            if (completed?.MagicLifecycle is not null)
            {
                // The trusted completed-rest producer supplies actual clock
                // and disposition evidence. Stage D alongside recovery; no
                // separate commit or silent fallback when planning fails.
                var combined = magic is null ? null :
                    await magic.ComposeAsync(state, completed, batch, cancellationToken);
                if (combined is null) return new("unresolved", Reason: "rest-magic-lifecycle-unresolved");
                batch = combined;
            }
            else
            {
                // Uncoordinated rest cannot bypass live effects.
                batch = batch with { RequireNoLiveMagicEffects = true };
            }
            var applied = await states.CommitVerifiedIntegerBatchAsync(characterId, batch, cancellationToken);
            return applied.Status == CharacterStateAccessStatus.Ready && applied.View is not null
                ? new("committed", applied.View)
                : new("character-unavailable", Reason: applied.Status.ToString());
        }
        catch (RulesCoreGatewayException e) { return new("native-rest-unavailable", Reason: e.Message); }
        catch (InvalidOperationException e) { return new("conflict", Reason: e.Message); }
        catch (JsonException) { return new("invalid-native-response"); }
        catch (ArgumentException) { return new("invalid-native-response"); }
        catch (NotSupportedException) { return new("native-rest-unavailable"); }
    }

    // Compare the persisted before-state, not a new mechanical projection.
    // Core independently resolves the transition. The supported commit slice
    // is living, positive HP with fully initialized class occurrence pools.
    public static bool MatchesSavedState(CharacterSheetRoot root, VerifiedCompletedRestSnapshot completed)
    {
        if (root is null || completed is null || root.CharacterId == Guid.Empty ||
            root.MutationRevision != completed.CharacterRevision ||
            completed.CharacterRevision is < 0 or long.MaxValue ||
            completed.RulesetId != "first-party-001" ||
            completed.Fingerprint is not { Length: 64 } fingerprint || !fingerprint.All(char.IsAsciiHexDigitLower) ||
            !Id(completed.RestEventId) || root.CurrentHitPoints is not > 0 ||
            root.DeathSaveSuccesses != 0 || root.DeathSaveFailures != 0 ||
            root.RulesInputs.Any(i => CharacterNativeHealthKeys.IsLegacyDice(i.Key) ||
                CharacterNativeHealthKeys.IsLegacyTemporary(i.Key)))
            return false;
        var context = completed.Context;
        var command = completed.Command;
        if (Text(context, "restEventId") != completed.RestEventId ||
            Long(command, "expectedRevision") != completed.CharacterRevision ||
            !Object(context, "health", out var health) ||
            Text(health, "ownerId") != root.CharacterId.ToString("D") ||
            Long(health, "revision") != root.MutationRevision ||
            Int(health, "currentHitPoints") != root.CurrentHitPoints ||
            Flag(health, "dead") != false || Flag(health, "stableAtZero") != false ||
            !Object(context, "character", out var projection) ||
            Text(projection, "rulesetId") != completed.RulesetId ||
            Text(projection, "fingerprint") != fingerprint ||
            Int(projection, "contractVersion") != 1 ||
            Text(projection, "status") is not ("partial" or "resolved") ||
            !Array(health, "hitDice", out var dice) || dice.GetArrayLength() is < 1 or > 100 ||
            !Array(projection, "resources", out var ordinary) || ordinary.GetArrayLength() > 200)
            return false;
        var balances = root.RulesInputs.Where(i => i.Kind == CharacterRulesInputKind.Resource)
            .ToDictionary(i => i.Key, i => i.IntegerValue, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pool in dice.EnumerateArray())
        {
            if (!Object(pool, "entitlement", out var entitlement) ||
                !Guid.TryParseExact(Text(entitlement, "occurrenceId"), "D", out var id) || id == Guid.Empty ||
                !seen.Add(CharacterNativeHealthKeys.HitDie(id)) ||
                !balances.TryGetValue(CharacterNativeHealthKeys.HitDie(id), out var remaining) ||
                remaining is not >= 0 || Int(pool, "remaining") != remaining)
                return false;
        }
        if (seen.Count != balances.Keys.Count(k => k.StartsWith(CharacterNativeHealthKeys.HitDiePrefix,
            StringComparison.Ordinal))) return false;
        var grant = root.RulesInputs.SingleOrDefault(i => i.Kind == CharacterRulesInputKind.StringFact &&
            i.Key == CharacterNativeHealthKeys.TemporaryGrant)?.TextValue;
        var temp = balances.GetValueOrDefault(CharacterNativeHealthKeys.TemporaryHitPoints);
        if (Object(health, "temporaryHitPoints", out var temporary))
        {
            if (!Id(grant) || Text(temporary, "grantId") != grant || temp is not > 0 ||
                Int(temporary, "remaining") != temp) return false;
        }
        else if (grant is not null || temp is not (null or 0) ||
            health.TryGetProperty("temporaryHitPoints", out var rawTemp) && rawTemp.ValueKind != JsonValueKind.Null)
            return false;
        // Recheck the actual managed envelope,
        // including unchanged usage history, before planning the rest.
        var magic = root.RulesInputs.Where(i => CharacterNativeMagicKeys.IsManaged(i.Key)).ToArray();
        bool hasOrdinary = Object(context, "ordinaryCasting", out var casting);
        if (magic.Length > 0)
        {
            if (magic.Length != 1 || magic[0].Key != CharacterOrdinaryCastingState.Key ||
                magic[0].Kind != CharacterRulesInputKind.StringFact ||
                magic[0].TextValue is not string encoded || !hasOrdinary ||
                root.RulesInputs.Any(i => CharacterOrdinaryCastingState.IsLegacyOrdinary(i.Key)))
                return false;
            try
            {
                if (!NativeOrdinaryCastingPlanTranslator.MatchesProjection(
                    CharacterOrdinaryCastingState.Decode(encoded),
                    System.Text.Json.Nodes.JsonNode.Parse(casting.GetRawText())))
                    return false;
            }
            catch (Exception e) when (e is ArgumentException or JsonException or InvalidOperationException)
            { return false; }
        }
        else if (context.TryGetProperty("ordinaryCasting", out var unexpected) &&
            unexpected.ValueKind != JsonValueKind.Null)
            return false;

        foreach (var resource in ordinary.EnumerateArray())
        {
            var id = Text(resource, "id");
            if (hasOrdinary && CharacterOrdinaryCastingState.IsLegacyOrdinary(id))
                continue;
            if (!Id(id) || !id!.StartsWith("resource.", StringComparison.Ordinal) ||
                CharacterNativeHealthKeys.IsManaged(id) || !seen.Add(id) ||
                !balances.TryGetValue(id, out var current) || current is not >= 0 ||
                Int(resource, "current") != current)
                return false;
        }
        // Do not omit an independent independent saved balance.
        return balances.Keys.All(key => CharacterNativeHealthKeys.IsManaged(key) || seen.Contains(key));
    }

    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160 &&
        id == id.Trim() && !id.Any(char.IsControl);
    private static bool Property(JsonElement value, string key, out JsonElement member)
    {
        member = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out member);
    }
    private static bool Object(JsonElement value, string key, out JsonElement member) =>
        Property(value, key, out member) && member.ValueKind == JsonValueKind.Object;
    private static bool Array(JsonElement value, string key, out JsonElement member) =>
        Property(value, key, out member) && member.ValueKind == JsonValueKind.Array;
    private static string? Text(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind == JsonValueKind.String ? member.GetString() : null;
    private static long? Long(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind == JsonValueKind.Number && member.TryGetInt64(out var n) ? n : null;
    private static int? Int(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind == JsonValueKind.Number && member.TryGetInt32(out var n) ? n : null;
    private static bool? Flag(JsonElement value, string key) =>
        Property(value, key, out var member) && member.ValueKind is JsonValueKind.True or JsonValueKind.False ? member.GetBoolean() : null;

}

public sealed record NativeCharacterRestBatchResult(CharacterVerifiedIntegerBatch? Batch = null,
    string? Reason = null);

/// <summary>Compare the verified plan with the local current state. Never
/// infer current balances, repair stale inputs, or translate arbitrary keys.
/// This supported first slice stays above zero HP; condition/death-save
/// transitions require their own coordinated authority.</summary>
public static class NativeCharacterRestPlanTranslator
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private const int Bound = 1_000_000;

    private sealed record Entitlement(string? OccurrenceId, string? SourceId, int? Faces, int? Maximum);
    private sealed record Pool(Entitlement? Entitlement, int? Remaining);
    private sealed record Temp(string? GrantId, int? Remaining);
    private sealed record Health(string? OwnerId, long? Revision, int? MaximumHitPoints,
        int? CurrentHitPoints, Temp? TemporaryHitPoints, bool? Dead, bool? StableAtZero,
        Pool[]? HitDice);
    private sealed record Resource(string? Id, int? Maximum, int? Current, string? Recovery);
    private sealed record Change(string? Status, string? ResourceId, int? Current, int? Maximum);
    private sealed record Result(string? Status, Health? Health, Change[]? Resources,
        bool? RecoveredFromZero, int? HitDiceSpent, int? HitPointsRegained);
    private sealed record Plan(int? ContractVersion, string? RulesetId, string? Fingerprint,
        Guid? CharacterId, long? CharacterRevision, string? RestEventId,
        bool? Committed, string? SupportedScope, string[]? EventIds,
        Health? PreviousHealth, Resource[]? PreviousResources, Result? Result);

    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) &&
        id.Length <= 160 && id == id.Trim() && !id.Any(char.IsControl);
    private static bool Number(int? n) => n is >= 0 and <= Bound;
    private static bool Key(string? key) => Id(key) && key == key!.ToLowerInvariant() &&
        key.StartsWith("resource.", StringComparison.Ordinal) &&
        !CharacterNativeHealthKeys.IsManaged(key) && !CharacterNativeHealthKeys.IsLegacyDice(key) &&
        !CharacterNativeHealthKeys.IsLegacyTemporary(key);

    public static NativeCharacterRestBatchResult Translate(CharacterStateView saved, string fingerprint,
        string restEventId, JsonNode response)
    {
        NativeCharacterRestBatchResult Fail(string reason) => new(Reason: reason);
        Plan? plan;
        try { plan = response.Deserialize<Plan>(Wire); }
        catch (JsonException) { return Fail("invalid-rest-plan"); }
        if (plan is null || plan.ContractVersion != 1 || plan.RulesetId != "first-party-001" ||
            plan.Fingerprint != fingerprint || plan.CharacterId != saved.CharacterId ||
            saved.ReadOnly || saved.MutationRevision is not long revision || revision < 0 || revision == long.MaxValue ||
            plan.CharacterRevision != revision || plan.RestEventId != restEventId || plan.Committed != false ||
            plan.SupportedScope != "verified-class-health-rest" ||
            plan.EventIds is not { Length: >= 1 and <= 1200 } events ||
            events[0] != restEventId || events.Any(e => !Id(e)) ||
            events.Distinct(StringComparer.Ordinal).Count() != events.Length ||
            plan.PreviousHealth is not { } previous || plan.Result is not { Status: "resolved" } result ||
            result.Health is not { } next)
            return Fail("rest-plan-identity-mismatch");

        if (previous.OwnerId != saved.CharacterId.ToString("D") || next.OwnerId != previous.OwnerId ||
            previous.Revision != revision || next.Revision != revision + 1 ||
            previous.Dead != false || next.Dead != false ||
            previous.StableAtZero != false || next.StableAtZero != false ||
            result.RecoveredFromZero != false || saved.DeathSaves.Successes != 0 || saved.DeathSaves.Failures != 0 ||
            previous.CurrentHitPoints is not (> 0 and <= Bound) || next.CurrentHitPoints is not (> 0 and <= Bound) ||
            previous.CurrentHitPoints != saved.CurrentHitPoints || next.CurrentHitPoints < previous.CurrentHitPoints ||
            previous.MaximumHitPoints is not (> 0 and <= Bound) || next.MaximumHitPoints != previous.MaximumHitPoints ||
            previous.CurrentHitPoints > previous.MaximumHitPoints || next.CurrentHitPoints > next.MaximumHitPoints ||
            result.HitPointsRegained != next.CurrentHitPoints - previous.CurrentHitPoints)
            return Fail("health-state-unresolved-or-stale");

        var inputs = saved.RulesInputs ?? [];
        var magicRows = inputs.Where(i => CharacterNativeMagicKeys.IsManaged(i.Key)).ToArray();
        CharacterOrdinaryCastingChange? castingChange = null;
        if (magicRows.Length > 0)
        {
            if (magicRows.Length != 1 || magicRows[0].Key != CharacterOrdinaryCastingState.Key ||
                magicRows[0].Kind != CharacterRulesInputKinds.StringFact ||
                magicRows[0].TextValue is not string encoded ||
                inputs.Any(i => CharacterOrdinaryCastingState.IsLegacyOrdinary(i.Key)))
                return Fail("managed-casting-state-conflict");
            try
            {
                var managed = CharacterOrdinaryCastingState.Decode(encoded);
                var translated = NativeOrdinaryCastingPlanTranslator.TranslateRest(managed,
                    response["previousOrdinaryCasting"], response["result"]?["ordinaryCasting"],
                    response["rest"]?.GetValue<int>());
                if (translated.Status != "resolved") return Fail(translated.Reason ?? "ordinary-rest-unresolved");
                castingChange = translated.Change;
            }
            catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
            { return Fail("invalid-ordinary-rest-plan"); }
        }
        else if (response["previousOrdinaryCasting"] is not null ||
            response["result"]?["ordinaryCasting"] is not null)
            return Fail("managed-casting-state-unavailable");
        if (inputs.Any(i => CharacterNativeHealthKeys.IsLegacyDice(i.Key) ||
            CharacterNativeHealthKeys.IsLegacyTemporary(i.Key)))
            return Fail("legacy-health-balance-unresolved");
        var resources = inputs.Where(i => i.Kind == CharacterRulesInputKinds.Resource).ToArray();
        if (resources.Select(i => i.Key).Distinct(StringComparer.Ordinal).Count() != resources.Length)
            return Fail("duplicate-saved-resource");
        var facts = inputs.Where(i => i.Kind == CharacterRulesInputKinds.StringFact &&
            i.Key == CharacterNativeHealthKeys.TemporaryGrant).ToArray();
        if (facts.Length > 1) return Fail("duplicate-temporary-grant");

        var typed = new List<CharacterHealthInputChange>();
        var integers = new List<CharacterIntegerStateMutation>
        {
            new(CharacterIntegerStateMutationTarget.CurrentHitPoints,
                CharacterIntegerStateMutationOperation.Set, next.CurrentHitPoints!.Value,
                ExpectedValue: previous.CurrentHitPoints)
        };
        if (previous.HitDice is not { Length: >= 1 and <= 100 } oldPools ||
            next.HitDice is not { } newPools || oldPools.Length != newPools.Length ||
            oldPools.Any(p => !ValidPool(p)) || newPools.Any(p => !ValidPool(p)) ||
            oldPools.Select(p => p.Entitlement!.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != oldPools.Length ||
            newPools.Select(p => p.Entitlement!.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != newPools.Length ||
            resources.Count(i => i.Key.StartsWith(CharacterNativeHealthKeys.HitDiePrefix, StringComparison.Ordinal)) != oldPools.Length)
            return Fail("hit-die-pools-unresolved");
        foreach (var pool in oldPools)
        {
            var entitlement = pool.Entitlement!;
            var matching = newPools.SingleOrDefault(p => p.Entitlement == entitlement);
            if (matching is null) return Fail("hit-die-entitlement-changed");
            var key = CharacterNativeHealthKeys.HitDie(Guid.Parse(entitlement.OccurrenceId!));
            if (resources.SingleOrDefault(i => i.Key == key)?.IntegerValue != pool.Remaining)
                return Fail("hit-die-balance-stale");
            if (matching.Remaining != pool.Remaining)
                typed.Add(new(key, new(pool.Remaining), new(matching.Remaining)));
        }

        // A rest may expire, but never originate, a temporary grant in this
        // supported scope. Absence is zero only if no grant or balance exists.
        var tempInput = resources.SingleOrDefault(i => i.Key == CharacterNativeHealthKeys.TemporaryHitPoints);
        var grant = facts.SingleOrDefault()?.TextValue;
        if (previous.TemporaryHitPoints is { } temp)
        {
            if (!Id(temp.GrantId) || temp.Remaining is not (> 0 and <= Bound) ||
                tempInput?.IntegerValue != temp.Remaining || grant != temp.GrantId ||
                next.TemporaryHitPoints is not null && next.TemporaryHitPoints != temp)
                return Fail("temporary-health-stale");
            if (next.TemporaryHitPoints is null)
            {
                typed.Add(new(CharacterNativeHealthKeys.TemporaryHitPoints, new(temp.Remaining), new(0)));
                typed.Add(new(CharacterNativeHealthKeys.TemporaryGrant, new(TextValue: grant), null));
            }
        }
        else if (grant is not null || tempInput is not null && tempInput.IntegerValue != 0 ||
            next.TemporaryHitPoints is not null)
            return Fail("temporary-health-unresolved");

        if (plan.PreviousResources is not { Length: <= 200 } before ||
            result.Resources is not { } after || before.Length != after.Length ||
            before.Any(r => r is null || !Key(r.Id) || !Number(r.Current) || !Number(r.Maximum) || r.Current > r.Maximum) ||
            after.Any(r => r is null || !Key(r.ResourceId) || r.Status != "resolved" ||
                !Number(r.Current) || !Number(r.Maximum) || r.Current > r.Maximum) ||
            before.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != before.Length ||
            after.Select(r => r.ResourceId).Distinct(StringComparer.Ordinal).Count() != after.Length)
            return Fail("resource-recovery-unresolved");
        foreach (var pool in before)
        {
            var change = after.SingleOrDefault(r => r.ResourceId == pool.Id);
            if (change is null || change.Maximum != pool.Maximum || change.Current < pool.Current ||
                resources.SingleOrDefault(i => i.Key == pool.Id)?.IntegerValue != pool.Current)
                return Fail("resource-balance-stale");
            integers.Add(new(CharacterIntegerStateMutationTarget.Resource,
                CharacterIntegerStateMutationOperation.Set, change.Current!.Value,
                pool.Id, pool.Current));
        }
        return new(new(revision, Array.AsReadOnly(events), integers.AsReadOnly(), typed.AsReadOnly(),
            OrdinaryCasting: castingChange));
    }

    private static bool ValidPool(Pool? pool) => pool?.Entitlement is { } e &&
        Guid.TryParseExact(e.OccurrenceId, "D", out var id) && id != Guid.Empty &&
        e.OccurrenceId == id.ToString("D") && Id(e.SourceId) &&
        e.Faces is >= 1 and <= 1000 && e.Maximum is >= 1 and <= Bound &&
        Number(pool.Remaining) && pool.Remaining <= e.Maximum;
}
