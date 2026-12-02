using CharacterSheet.Domain.Characters;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Bounded wire values from Rules Core's detached ordinary resource
/// plan. These do not constitute authorization for a persisted operation.</summary>
public sealed record OrdinaryCastingBalanceChange(string ResourceId, int Expected, int Next);
public sealed record OrdinaryCastingTierChange(int ExpectedMask, int NextMask);
public sealed record OrdinaryCastingPlan(string Status,
    IReadOnlyList<OrdinaryCastingBalanceChange> Mutations,
    OrdinaryCastingTierChange? TierUsage = null, bool PreviewOnly = true);
public sealed record OrdinaryCastingTranslation(string Status,
    CharacterOrdinaryCastingChange? Change = null, string? Reason = null);

/// <summary>Translate already evaluated resource arithmetic against a saved
/// ordinary profile. No spell cost, maximum, recovery schedule or source
/// entitlement is calculated here. A trusted application authority must
/// bind the native response to the exact verified operation, catalog and
/// root revision before committing it in a CharacterVerifiedIntegerBatch.</summary>
public static class NativeOrdinaryCastingPlanTranslator
{
    private sealed record ProjectedResource(string? Id, int? Maximum, int? Current, string? Recovery);
    private sealed record Projection(string? Status, int? Profile, int? EffectiveLevel,
        int? MaximumTier, ProjectedResource[]? Resources, int? HighTierMask);

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    // Match the complete prior projection, including unchanged balances.
    // The maximum and tier rules remain Core-owned.
    public static bool MatchesProjection(CharacterOrdinaryCastingState saved, JsonNode? node)
    {
        try
        {
            saved.Encode();
            var p = node?.Deserialize<Projection>(Wire);
            if (p is not { Status: "resolved", EffectiveLevel: > 0 and <= 20,
                    MaximumTier: >= 1 and <= 9, Resources: { Length: >= 1 and <= 9 } resources } ||
                p.HighTierMask != saved.HighTierMask ||
                resources.Any(r => r is null || r.Maximum is not (> 0 and <= 1_000_000) ||
                    r.Current is not (>= 0) || r.Current > r.Maximum || r.Recovery != "long-rest") ||
                resources.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != resources.Length)
                return false;
            if (saved.Profile == "spell-points")
                return p.Profile == 0 && resources.Length == 1 &&
                    resources[0].Id == "resource.spell-points" && resources[0].Current == saved.Points;
            return p.Profile == 1 && resources.Length == saved.SlotsByTier!.Count &&
                resources.Length == p.MaximumTier && resources.Select((r, i) =>
                    r.Id == "resource.spell-slot." + (i + 1) &&
                    r.Current == saved.SlotsByTier[i]).All(value => value);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        { return false; }
    }

    /// <summary>Translate an independently authorized, exact Core operation
    /// response into the existing root-revision transaction. Not a public
    /// request translator or a source of verified operation evidence.</summary>
    public static CharacterVerifiedIntegerBatch? TranslateOperation(CharacterStateView saved,
        string fingerprint, string eventId, int operation, JsonNode response) =>
        TranslateOperationCore(saved, saved.CharacterId.ToString("D"), fingerprint, eventId, operation, response);

    /// <summary>Workstream A binds the authenticated owner separately from
    /// the character identity. A paid cast must identify the exact verified
    /// grant and, where relevant, its acquisition event. The caller already
    /// established first entitlement or actual completed cast evidence.</summary>
    public static CharacterVerifiedIntegerBatch? TranslateVerifiedOperation(CharacterStateView saved,
        string ownerId, string fingerprint, string eventId, int operation, JsonNode response,
        string? expectedGrantId = null, string? expectedAcquisitionEventId = null)
    {
        try
        {
            if (!ValidIdentity(ownerId) ||
                response["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
                operation == 1 && !ValidIdentity(expectedGrantId) ||
                operation == 0 && (expectedGrantId is not null || expectedAcquisitionEventId is not null) ||
                response["grantId"]?.GetValue<string>() != expectedGrantId ||
                response["acquisitionEventId"]?.GetValue<string>() != expectedAcquisitionEventId)
                return null;
            return TranslateOperationCore(saved, ownerId, fingerprint, eventId, operation, response);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        { return null; }
    }

    private static bool ValidIdentity(string? id) => id is { Length: > 0 and <= 256 } &&
        id == id.Trim() && !id.Any(char.IsControl);

    private static CharacterVerifiedIntegerBatch? TranslateOperationCore(CharacterStateView saved,
        string ownerId, string fingerprint, string eventId, int operation, JsonNode response)
    {
        try
        {
            if (saved.ReadOnly || saved.MutationRevision is not long revision || revision < 0 ||
                revision == long.MaxValue || string.IsNullOrWhiteSpace(eventId) ||
                eventId.Length > 160 || eventId != eventId.Trim() || eventId.Any(char.IsControl) ||
                fingerprint.Length != 64 || !fingerprint.All(char.IsAsciiHexDigitLower) ||
                operation is not (0 or 1) ||
                response["status"]?.GetValue<string>() != "resolved" ||
                response["committed"]?.GetValue<bool>() != false ||
                response["ownerId"]?.GetValue<string>() != ownerId ||
                response["rulesetId"]?.GetValue<string>() != "first-party-001" ||
                response["fingerprint"]?.GetValue<string>() != fingerprint ||
                response["eventId"]?.GetValue<string>() != eventId ||
                response["expectedRevision"]?.GetValue<long>() != revision ||
                response["operation"]?.GetValue<int>() != operation ||
                response["next"] is not JsonObject nextNode)
                return null;
            var inputs = saved.RulesInputs ?? [];
            if (inputs.Any(row => CharacterOrdinaryCastingState.IsLegacyOrdinary(row.Key)))
                return null;
            var managed = inputs.Where(row => CharacterNativeMagicKeys.IsManaged(row.Key)).ToArray();
            CharacterOrdinaryCastingChange? change;
            if (operation == 0)
            {
                // The owning authority has already verified the first-
                // entitlement event. No implicit initialization from a missing row.
                if (managed.Length != 0 || response["previous"] is not null ||
                    response["expenditure"] is not null || response["grantId"] is not null)
                    return null;
                var next = nextNode.Deserialize<Projection>(Wire);
                if (next?.Resources is not { Length: >= 1 and <= 9 } resources ||
                    resources.Any(r => r is null || r.Maximum is not (> 0 and <= 1_000_000) ||
                        r.Current != r.Maximum))
                    return null;
                var initial = next.Profile switch
                {
                    0 when resources.Length == 1 => new CharacterOrdinaryCastingState(
                        "spell-points", resources[0].Current, next.HighTierMask),
                    1 => new CharacterOrdinaryCastingState("spell-slots",
                        SlotsByTier: resources.Select(r => r.Current!.Value).ToArray()),
                    _ => null
                };
                if (initial is null || !MatchesProjection(initial, nextNode) ||
                    initial.Profile == "spell-points" && initial.HighTierMask != 0)
                    return null;
                var profiles = inputs.Where(i => i.Kind == CharacterRulesInputKinds.Choice &&
                    i.Key == "spellcasting.resource-system").ToArray();
                if (profiles.Length > 1 || (profiles.Length == 1
                    ? profiles[0].TextValue != initial.Profile : initial.Profile != "spell-points"))
                    return null;
                change = new(null, initial);
            }
            else
            {
                if (managed.Length != 1 || managed[0].Key != CharacterOrdinaryCastingState.Key ||
                    managed[0].Kind != CharacterRulesInputKinds.StringFact ||
                    managed[0].TextValue is not string encoded ||
                    response["grantId"]?.GetValue<string>() is not { Length: > 0 } ||
                    response["expenditure"] is not JsonObject expense ||
                    expense["previewOnly"]?.GetValue<bool>() != true)
                    return null;
                var current = CharacterOrdinaryCastingState.Decode(encoded);
                if (!MatchesProjection(current, response["previous"])) return null;
                var plan = expense.Deserialize<OrdinaryCastingPlan>(Wire);
                if (plan is null || plan.Mutations is not { Count: 1 } ||
                    plan.Mutations[0] is not { } mutation || mutation.Next >= mutation.Expected ||
                    plan.TierUsage is { } tier && (tier.NextMask & tier.ExpectedMask) != tier.ExpectedMask)
                    return null;
                var result = Translate(current, plan);
                if (result.Status != "resolved" || result.Change is not { } paid ||
                    !MatchesProjection(paid.Next, nextNode))
                    return null;
                change = paid;
            }
            return new CharacterVerifiedIntegerBatch(revision, [eventId], [], OrdinaryCasting: change);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException
            or FormatException or OverflowException)
        { return null; }
    }

    /// <summary>Translate Core's resolved advancement resource transition.
    /// This is deliberately not a standalone batch or a level mutation.
    /// The owning advancement operation must commit the verified level event,
    /// all resulting state and this optional change in one authoritative boundary.
    /// Core determines the policy, effective progression and new balances.</summary>
    public static OrdinaryCastingTranslation TranslateVerifiedAdvancement(CharacterStateView saved,
        string ownerId, string fingerprint, string eventId, JsonNode response)
    {
        OrdinaryCastingTranslation Fail(string reason) => new("unresolved", Reason: reason);
        try
        {
            if (saved.ReadOnly || saved.CharacterId == Guid.Empty ||
                saved.MutationRevision is not long revision || revision is < 0 or long.MaxValue ||
                !ValidIdentity(ownerId) || !ValidIdentity(eventId) || eventId.Length > 160 ||
                fingerprint is not { Length: 64 } || !fingerprint.All(char.IsAsciiHexDigitLower) ||
                response["status"]?.GetValue<string>() != "resolved" ||
                response["committed"]?.GetValue<bool>() != false ||
                response["ownerId"]?.GetValue<string>() != ownerId ||
                response["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
                response["rulesetId"]?.GetValue<string>() != "first-party-001" ||
                response["fingerprint"]?.GetValue<string>() != fingerprint ||
                response["eventId"]?.GetValue<string>() != eventId ||
                response["expectedRevision"]?.GetValue<long>() != revision ||
                response["operation"]?.GetValue<int>() != 2 ||
                response["expenditure"] is not null || response["grantId"] is not null ||
                response["acquisitionEventId"] is not null)
                return Fail("advancement-plan-identity-mismatch");
            var inputs = saved.RulesInputs ?? [];
            var managed = inputs.Where(row => CharacterNativeMagicKeys.IsManaged(row.Key)).ToArray();
            if (inputs.Any(row => CharacterOrdinaryCastingState.IsLegacyOrdinary(row.Key)) ||
                managed.Length != 1 || managed[0].Kind != CharacterRulesInputKinds.StringFact ||
                managed[0].Key != CharacterOrdinaryCastingState.Key ||
                managed[0].TextValue is not string encoded)
                return Fail("ordinary-state-unavailable");
            var current = CharacterOrdinaryCastingState.Decode(encoded);
            if (!MatchesProjection(current, response["previous"]))
                return Fail("ordinary-state-stale");
            var prior = response["previous"]!.Deserialize<Projection>(Wire)!;
            var next = response["next"]?.Deserialize<Projection>(Wire);
            if (next is null || next.Profile != prior.Profile ||
                next.EffectiveLevel < prior.EffectiveLevel ||
                next.HighTierMask != current.HighTierMask ||
                next.Resources is not { Length: >= 1 and <= 9 } resources ||
                resources.Any(r => r is null || r.Current is not >= 0))
                return Fail("ordinary-next-state-invalid");
            CharacterOrdinaryCastingState? result = next.Profile switch
            {
                0 when resources.Length == 1 => new("spell-points", resources[0].Current, next.HighTierMask),
                1 => new("spell-slots", SlotsByTier: resources.Select(r => r.Current!.Value).ToArray()),
                _ => null
            };
            if (result is null || !MatchesProjection(result, response["next"]))
                return Fail("ordinary-next-state-invalid");
            return result.Encode() == current.Encode() ? new("resolved") :
                new("resolved", new(current, result));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException)
        { return Fail("invalid-advancement-plan"); }
    }

    public static OrdinaryCastingTranslation TranslateRest(CharacterOrdinaryCastingState saved,
        JsonNode? previous, JsonNode? result, int? rest)
    {
        OrdinaryCastingTranslation Fail(string reason) => new("unresolved", Reason: reason);
        if (!MatchesProjection(saved, previous) || rest is not (0 or 1) || result is null)
            return Fail("ordinary-rest-projection-unresolved");
        try
        {
            if (result["previewOnly"]?.GetValue<bool>() != true)
                return Fail("ordinary-rest-plan-invalid");
            var plan = result.Deserialize<OrdinaryCastingPlan>(Wire);
            if (plan is null) return Fail("ordinary-rest-plan-invalid");
            var translated = Translate(saved, plan);
            if (translated.Status != "resolved") return translated;
            if (rest == 0)
                return translated.Change is null ? translated : Fail("ordinary-short-rest-changed");
            var projection = previous!.Deserialize<Projection>(Wire)!;
            var next = translated.Change?.Next ?? saved;
            if (next.Profile == "spell-points")
            {
                if (next.Points != projection.Resources![0].Maximum || next.HighTierMask != 0)
                    return Fail("ordinary-long-rest-incomplete");
            }
            else if (!projection.Resources!.Select(r => r.Maximum!.Value)
                .SequenceEqual(next.SlotsByTier!))
                return Fail("ordinary-long-rest-incomplete");
            return translated;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        { return Fail("ordinary-rest-plan-invalid"); }
    }

    public static OrdinaryCastingTranslation Translate(CharacterOrdinaryCastingState saved,
        OrdinaryCastingPlan plan)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(plan);
        OrdinaryCastingTranslation Fail(string reason) => new("unresolved", Reason: reason);
        try { saved.Encode(); }
        catch (ArgumentException) { return Fail("saved-casting-state-invalid"); }
        if (plan.Status != "resolved" || !plan.PreviewOnly ||
            plan.Mutations is null || plan.Mutations.Count > 9 ||
            plan.Mutations.Any(m => m is null || m.Expected < 0 || m.Next < 0 ||
                m.Expected == m.Next) ||
            plan.Mutations.Select(m => m.ResourceId).Distinct(StringComparer.Ordinal).Count() !=
                plan.Mutations.Count)
            return Fail("native-resource-plan-unresolved");
        CharacterOrdinaryCastingState next;
        if (saved.Profile == "spell-points")
        {
            if (plan.Mutations.Count > 1) return Fail("point-profile-mismatch");
            var points = saved.Points;
            var mask = saved.HighTierMask;
            if (plan.Mutations.SingleOrDefault() is { } balance)
            {
                if (balance.ResourceId != "resource.spell-points" || balance.Expected != points)
                    return Fail("point-balance-stale");
                points = balance.Next;
            }
            if (plan.TierUsage is { } tier)
            {
                if (tier.ExpectedMask != mask || tier.NextMask is < 0 or > 15 ||
                    tier.ExpectedMask == tier.NextMask)
                    return Fail("tier-history-stale");
                mask = tier.NextMask;
            }
            next = saved with { Points = points, HighTierMask = mask };
        }
        else
        {
            if (plan.TierUsage is not null) return Fail("slot-profile-mismatch");
            var slots = saved.SlotsByTier!.ToArray();
            foreach (var balance in plan.Mutations)
            {
                const string prefix = "resource.spell-slot.";
                if (balance.ResourceId is null || !balance.ResourceId.StartsWith(prefix, StringComparison.Ordinal) ||
                    !int.TryParse(balance.ResourceId.AsSpan(prefix.Length), out var tier) ||
                    tier < 1 || tier > slots.Length || balance.ResourceId != prefix + tier ||
                    slots[tier - 1] != balance.Expected)
                    return Fail("slot-balance-stale");
                slots[tier - 1] = balance.Next;
            }
            next = saved with { SlotsByTier = slots };
        }
        try
        {
            return next.Encode() == saved.Encode()
                ? new("resolved")
                : new("resolved", new(saved, next));
        }
        catch (ArgumentException) { return Fail("next-casting-state-invalid"); }
    }
}
