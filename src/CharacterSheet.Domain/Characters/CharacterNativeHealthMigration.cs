namespace CharacterSheet.Domain.Characters;

/// <summary>Existing RulesInputs remain the sole store of current balances.
/// Native occurrence keys distinguish pools even when dice have the same size.
/// The grant fact records exact temporary HP provenance, not another balance.</summary>
public static class CharacterNativeHealthKeys
{
    public const string HitDiePrefix = "resource.hit-die.native.";
    public const string TemporaryHitPoints = "resource.temporary-hit-points.native";
    public const string TemporaryGrant = "health.native.temporary-grant";
    public const string LegacyAggregate = "resource.hit-dice";
    public const string LegacyTemporary = "resource.temporary-hit-points";

    public static string HitDie(Guid occurrenceId) => occurrenceId != Guid.Empty
        ? HitDiePrefix + occurrenceId.ToString("D")
        : throw new ArgumentException("An exact class occurrence is required.");

    public static bool IsManaged(string? key)
    {
        var normalized = key?.Trim().ToLowerInvariant();
        return normalized is not null &&
            (normalized.StartsWith(HitDiePrefix, StringComparison.Ordinal) ||
             normalized == TemporaryHitPoints ||
             normalized.StartsWith("health.native.", StringComparison.Ordinal));
    }

    public static bool IsLegacyDice(string key) => key == LegacyAggregate ||
        key.StartsWith("resource.hit-die.", StringComparison.Ordinal) && !IsManaged(key);

    public static bool IsLegacyTemporary(string key) =>
        key.StartsWith(LegacyTemporary, StringComparison.Ordinal) && !IsManaged(key);

    public static CharacterRulesInputKind? Kind(string key) =>
        key == TemporaryGrant ? CharacterRulesInputKind.StringFact :
        key == TemporaryHitPoints || IsLegacyDice(key) || IsLegacyTemporary(key) ||
        key.StartsWith(HitDiePrefix, StringComparison.Ordinal) &&
            Guid.TryParseExact(key[HitDiePrefix.Length..], "D", out var id) && id != Guid.Empty
            ? CharacterRulesInputKind.Resource : null;
}

/// <summary>Null value means absence; exact expected value distinguishes
/// initialization, replacement, and removal. Only health-owned keys are allowed.</summary>
public sealed record CharacterHealthInputValue(int? IntegerValue = null, string? TextValue = null);
public sealed record CharacterHealthInputChange(string Key, CharacterHealthInputValue? Expected,
    CharacterHealthInputValue? Next);
public sealed record CharacterHealthStoredInput(string Key, CharacterHealthInputValue Value);
public sealed record CharacterHealthPoolEntitlement(Guid OccurrenceId, string ClassId, int Faces, int Maximum);
public sealed record CharacterHealthPoolAllocation(Guid OccurrenceId, int Remaining);
public sealed record CharacterHealthInputPlan(string Status,
    IReadOnlyList<CharacterHealthInputChange> Changes, string? Reason = null);

/// <summary>Pure migration plans over host-verified saved inputs and current
/// native entitlements. Never infer missing balances or reset spent dice.
/// The host must authorize allocation and persist against the original revision.</summary>
public static class CharacterNativeHealthMigration
{
    public static CharacterHealthInputPlan PlanDice(
        IReadOnlyList<CharacterHealthStoredInput> saved,
        IReadOnlyList<CharacterHealthPoolEntitlement> entitlements,
        IReadOnlyList<CharacterHealthPoolAllocation>? allocation = null)
    {
        CharacterHealthInputPlan Fail(string reason) => new("unresolved", [], reason);
        if (saved is null || entitlements is null || entitlements.Count is < 1 or > 100 ||
            saved.Any(x => x is null || string.IsNullOrWhiteSpace(x.Key) || x.Value is null) ||
            saved.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != saved.Count ||
            entitlements.Any(x => x is null || x.OccurrenceId == Guid.Empty ||
                string.IsNullOrWhiteSpace(x.ClassId) || x.ClassId != x.ClassId.Trim().ToLowerInvariant() ||
                x.Faces is < 1 or > 1000 || x.Maximum is < 1 or > 1000) ||
            entitlements.Select(x => x.OccurrenceId).Distinct().Count() != entitlements.Count)
            return Fail("Invalid saved inputs or earned Hit Die entitlements.");
        var managed = saved.Where(x => x.Key.StartsWith(CharacterNativeHealthKeys.HitDiePrefix,
            StringComparison.Ordinal)).ToArray();
        var legacy = saved.Where(x => CharacterNativeHealthKeys.IsLegacyDice(x.Key)).ToArray();
        bool ValidAmount(CharacterHealthStoredInput value) =>
            value.Value.IntegerValue is >= 0 and <= 100000 && value.Value.TextValue is null;
        if (managed.Length > 0)
        {
            if (legacy.Length != 0 || managed.Length != entitlements.Count ||
                !entitlements.All(e => managed.Any(x => x.Key == CharacterNativeHealthKeys.HitDie(e.OccurrenceId) &&
                    ValidAmount(x) && x.Value.IntegerValue <= e.Maximum)))
                return Fail("Existing native pools conflict with legacy balances or changed entitlements.");
            return new("already-migrated", []);
        }
        if (legacy.Length == 0)
            return Fail("No saved balance; independently authorized initialization is required.");
        if (legacy.Any(x => !ValidAmount(x)))
            return Fail("Invalid legacy balance.");
        var aggregate = legacy.SingleOrDefault(x => x.Key == CharacterNativeHealthKeys.LegacyAggregate);
        IReadOnlyList<CharacterHealthPoolAllocation> chosen;
        if (aggregate is not null)
        {
            if (legacy.Length != 1) return Fail("Aggregate and class balances overlap.");
            if (allocation is null && entitlements.Count == 1)
                chosen = [new(entitlements[0].OccurrenceId, aggregate.Value.IntegerValue!.Value)];
            else if (allocation is null) return new("allocation-required", [],
                "Allocate the exact saved total among the earned pools.");
            else chosen = allocation;
            if (chosen.Any(x => x is null || x.Remaining < 0 || x.Remaining > 1000) ||
                chosen.Sum(x => (long)x.Remaining) != aggregate.Value.IntegerValue)
                return Fail("Allocation must conserve the existing unspent total.");
        }
        else
        {
            if (allocation is not null || legacy.Length != entitlements.Count ||
                entitlements.Select(e => e.ClassId).Distinct(StringComparer.Ordinal).Count() != entitlements.Count)
                return Fail("Class-keyed balances require a unique matching occurrence for every pool.");
            var resolved = new List<CharacterHealthPoolAllocation>();
            foreach (var e in entitlements)
            {
                var old = legacy.SingleOrDefault(x => x.Key == "resource.hit-die." + e.ClassId);
                if (old is null) return Fail("Unknown or missing legacy class pool.");
                resolved.Add(new(e.OccurrenceId, old.Value.IntegerValue!.Value));
            }
            chosen = resolved;
        }
        if (chosen.Count != entitlements.Count || chosen.Any(x => x is null || x.Remaining < 0) ||
            chosen.Select(x => x.OccurrenceId).Distinct().Count() != chosen.Count ||
            !entitlements.All(e => chosen.Any(x => x.OccurrenceId == e.OccurrenceId && x.Remaining <= e.Maximum)))
            return Fail("Allocation must cover each exact earned pool within its maximum.");
        var changes = legacy.Select(x => new CharacterHealthInputChange(x.Key, x.Value, null))
            .Concat(chosen.Select(x => new CharacterHealthInputChange(
                CharacterNativeHealthKeys.HitDie(x.OccurrenceId), null, new(x.Remaining)))).ToArray();
        return new("resolved", Array.AsReadOnly(changes));
    }

    /// <summary>Bind an existing temporary HP balance to independently verified
    /// source evidence. An unknown positive source is never guessed.</summary>
    public static CharacterHealthInputPlan PlanTemporary(
        IReadOnlyList<CharacterHealthStoredInput> saved, string? verifiedGrantId)
    {
        CharacterHealthInputPlan Fail(string reason) => new("unresolved", [], reason);
        if (saved is null || saved.Any(x => x is null || string.IsNullOrWhiteSpace(x.Key) || x.Value is null) ||
            saved.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != saved.Count)
            return Fail("Invalid saved inputs.");
        var existing = saved.Where(x => x.Key == CharacterNativeHealthKeys.TemporaryHitPoints ||
            x.Key == CharacterNativeHealthKeys.TemporaryGrant).ToArray();
        var legacy = saved.Where(x => CharacterNativeHealthKeys.IsLegacyTemporary(x.Key)).ToArray();
        if (existing.Length > 0) return Fail("Existing native temporary HP must be resolved, not reinitialized.");
        if (legacy.Length != 1 || legacy[0].Key != CharacterNativeHealthKeys.LegacyTemporary ||
            legacy[0].Value.IntegerValue is not int amount || amount is < 0 or > 1_000_000 ||
            legacy[0].Value.TextValue is not null)
            return Fail("One unambiguous legacy temporary HP balance is required.");
        if (amount > 0 && (string.IsNullOrWhiteSpace(verifiedGrantId) || verifiedGrantId.Length > 160 ||
            verifiedGrantId != verifiedGrantId.Trim() || verifiedGrantId.Any(char.IsControl)))
            return Fail("Positive temporary HP requires verified grant identity.");
        var changes = new List<CharacterHealthInputChange>
        {
            new(legacy[0].Key, legacy[0].Value, null),
            new(CharacterNativeHealthKeys.TemporaryHitPoints, null, new(amount))
        };
        if (amount > 0) changes.Add(new(CharacterNativeHealthKeys.TemporaryGrant, null, new(TextValue: verifiedGrantId)));
        return new("resolved", changes.AsReadOnly());
    }
}
