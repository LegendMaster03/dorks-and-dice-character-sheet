using CharacterSheet.Domain.Characters;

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
