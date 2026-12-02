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
