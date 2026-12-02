using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CharacterSheet.Domain.Characters;

// D's scope snapshot, with numeric enum values matching the pinned Core wire.
public enum CharacterMagicEffectPhase { Pending, Active, Suppressed, Terminated }
public sealed record CharacterMagicMaintenance(string Id, int Kind, string ResponsibleActorId,
    string PolicyId, long? Deadline = null, string? ActionType = null, int? MissedDeadline = null);
public sealed record CharacterMagicCapacity(string PoolId, int Amount);
public sealed record CharacterMagicCapacityBudget(string PoolId, int Maximum);
public sealed record CharacterMagicSuppression(string Id, long? ExpiresAt);
public sealed record CharacterMagicTrigger(string ObservableKind, string EligibleActorId,
    string PayloadId, string? RequiredActionType = null);
public sealed record CharacterMagicOccurrence(string Id, string EffectId, string SourceId,
    string SourceOccurrenceId, string CreationEventId, string CasterId, string[] RecipientIds,
    int? PaidTier, int EffectiveMagicalLevel, CharacterMagicEffectPhase Phase, long CreatedAt,
    long? ExpiresAt, CharacterMagicMaintenance[] Maintenance, CharacterMagicCapacity? Reservation,
    string? ReplacementKey, CharacterMagicSuppression[] Suppressions,
    CharacterMagicTrigger? Trigger = null, string? CarrierId = null, string? EndReason = null);
public sealed record CharacterMagicLifecycleReceipt(string EventId, string Digest, string? ConsumedActionId);

/// <summary>One character-owned scope. Revision is D's independent scope
/// revision, not the root CAS token. This is persisted state, not permission
/// to advance time, consume a trigger, project a modifier or cast a spell.</summary>
public sealed record CharacterMagicLifecycleState(string RulesetId, string Fingerprint,
    string ScopeId, long Revision, long Tick, CharacterMagicOccurrence[] Occurrences,
    CharacterMagicCapacityBudget[] CapacityBudgets, CharacterMagicLifecycleReceipt[] Receipts)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private const int MaxEntries = 100_000;
    private const int MaxBytes = 4 * 1024 * 1024;
    private static bool Id(string? x) => x is { Length: > 0 and <= 256 } &&
        x == x.Trim() && !x.Any(char.IsControl);
    private static bool OptionalId(string? x) => x is null || Id(x);
    private static bool Unique(IEnumerable<string> x) => x.Distinct(StringComparer.Ordinal).Count() == x.Count();
    private static bool ScopeActor(string id, string scope) => id == scope;

    public string Encode()
    {
        if (RulesetId != "first-party-001" || Fingerprint is not { Length: 64 } ||
            !Fingerprint.All(char.IsAsciiHexDigitLower) ||
            !Guid.TryParseExact(ScopeId, "D", out var scope) || scope == Guid.Empty || ScopeId != scope.ToString("D") ||
            Revision is < 0 or long.MaxValue || Tick < 0 ||
            Occurrences is null || Occurrences.Length > MaxEntries ||
            CapacityBudgets is null || CapacityBudgets.Length > MaxEntries ||
            Receipts is null || Receipts.Length > MaxEntries ||
            Occurrences.Any(x => !ValidOccurrence(x)) || !Unique(Occurrences.Select(x => x.Id)) ||
            CapacityBudgets.Any(x => x is null || !Id(x.PoolId) || x.Maximum is < 0 or > MaxEntries) ||
            !Unique(CapacityBudgets.Select(x => x.PoolId)) ||
            Receipts.Any(x => x is null || !Id(x.EventId) || x.Digest is not { Length: 64 } ||
                !x.Digest.All(char.IsAsciiHexDigit) || !OptionalId(x.ConsumedActionId)) ||
            !Unique(Receipts.Select(x => x.EventId)) ||
            !Unique(Receipts.Where(x => x.ConsumedActionId is not null).Select(x => x.ConsumedActionId!)) ||
            Occurrences.Any(x => !Receipts.Any(r => r.EventId == x.CreationEventId)))
            throw new ArgumentException("Invalid or externally owned magical lifecycle snapshot.");
        var encoded = JsonSerializer.Serialize(this, Wire);
        if (Encoding.UTF8.GetByteCount(encoded) > MaxBytes)
            throw new ArgumentException("Magical lifecycle snapshot exceeds the supported storage limit.");
        return encoded;
    }

    private bool ValidOccurrence(CharacterMagicOccurrence? x)
    {
        if (x is null || !Id(x.Id) || !Id(x.EffectId) || !Id(x.SourceId) ||
            !Id(x.SourceOccurrenceId) || !Id(x.CreationEventId) || !ScopeActor(x.CasterId, ScopeId) ||
            x.RecipientIds is null || x.RecipientIds.Length > 1000 ||
            x.RecipientIds.Any(r => !ScopeActor(r, ScopeId)) || !Unique(x.RecipientIds) ||
            x.PaidTier is < 0 or > 9 || x.EffectiveMagicalLevel is < 0 or > 9 ||
            !Enum.IsDefined(x.Phase) || x.CreatedAt < 0 || x.CreatedAt > Tick ||
            x.ExpiresAt is long expiry && expiry <= x.CreatedAt ||
            x.Maintenance is null || x.Maintenance.Length > 100 ||
            x.Maintenance.Any(m => m is null || !Id(m.Id) || !Id(m.PolicyId) ||
                !ScopeActor(m.ResponsibleActorId, ScopeId) || m.Kind is < 0 or > 4 ||
                !OptionalId(m.ActionType) || m.MissedDeadline is < 0 or > 3) ||
            !Unique(x.Maintenance.Select(m => m.Id)) ||
            x.Reservation is { } r && (!Id(r.PoolId) || r.Amount is < 1 or > MaxEntries) ||
            !OptionalId(x.ReplacementKey) || !OptionalId(x.CarrierId) ||
            x.Suppressions is null || x.Suppressions.Length > 100 ||
            x.Suppressions.Any(s => s is null || !Id(s.Id) || s.ExpiresAt is long e && e <= Tick) ||
            !Unique(x.Suppressions.Select(s => s.Id)) ||
            (x.Phase == CharacterMagicEffectPhase.Suppressed) != (x.Suppressions.Length > 0) ||
            (x.Phase == CharacterMagicEffectPhase.Terminated) != Id(x.EndReason) ||
            x.Trigger is { } t && (!Id(t.ObservableKind) || !ScopeActor(t.EligibleActorId, ScopeId) ||
                !Id(t.PayloadId) || !OptionalId(t.RequiredActionType)) ||
            x.Phase == CharacterMagicEffectPhase.Pending && (x.Trigger is null || !Id(x.CarrierId)) ||
            x.Phase is CharacterMagicEffectPhase.Active or CharacterMagicEffectPhase.Suppressed && x.Trigger is not null)
            return false;
        return x.Phase == CharacterMagicEffectPhase.Terminated ||
            !(x.ExpiresAt is long end && end <= Tick ||
                x.Maintenance.Any(m => m.Deadline is long d && d <= Tick));
    }

    public static CharacterMagicLifecycleState Decode(string encoded)
    {
        try
        {
            var state = JsonSerializer.Deserialize<CharacterMagicLifecycleState>(encoded, Wire)
                ?? throw new ArgumentException("Invalid magical lifecycle snapshot.");
            if (state.Encode() != encoded) throw new ArgumentException("Noncanonical magical lifecycle snapshot.");
            return state;
        }
        catch (JsonException e) { throw new ArgumentException("Invalid magical lifecycle snapshot.", e); }
    }

    public static string ReceiptId(string eventId) => "native-lifecycle:" +
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(eventId)));

    // Structural continuity only. D independently decides lifecycle policy.
    // This check never calculates expiry, concentration, capacity or stacking.
    public static string[] ValidateTransition(CharacterMagicLifecycleState before,
        CharacterMagicLifecycleState next)
    {
        before.Encode();
        next.Encode();
        var added = next.Receipts.Skip(before.Receipts.Length).ToArray();
        if (before.RulesetId != next.RulesetId || before.Fingerprint != next.Fingerprint ||
            before.ScopeId != next.ScopeId || next.Tick < before.Tick ||
            added.Length is < 1 or > 1200 || next.Revision - before.Revision != added.Length ||
            !before.CapacityBudgets.SequenceEqual(next.CapacityBudgets) ||
            !before.Receipts.SequenceEqual(next.Receipts.Take(before.Receipts.Length)) ||
            before.Occurrences.Any(old =>
            {
                var current = next.Occurrences.SingleOrDefault(x => x.Id == old.Id);
                return current is null ||
                    current.EffectId != old.EffectId || current.SourceId != old.SourceId ||
                    current.SourceOccurrenceId != old.SourceOccurrenceId ||
                    current.CreationEventId != old.CreationEventId || current.CasterId != old.CasterId ||
                    !current.RecipientIds.SequenceEqual(old.RecipientIds) ||
                    current.PaidTier != old.PaidTier || current.EffectiveMagicalLevel != old.EffectiveMagicalLevel ||
                    current.CreatedAt != old.CreatedAt || current.ExpiresAt != old.ExpiresAt ||
                    current.Reservation != old.Reservation || current.ReplacementKey != old.ReplacementKey ||
                    current.Trigger != old.Trigger || current.CarrierId != old.CarrierId ||
                    old.Phase == CharacterMagicEffectPhase.Terminated &&
                        JsonSerializer.Serialize(old, Wire) != JsonSerializer.Serialize(current, Wire);
            }) ||
            next.Occurrences.Where(x => !before.Occurrences.Any(o => o.Id == x.Id))
                .Any(x => !added.Any(r => r.EventId == x.CreationEventId)))
            throw new ArgumentException("Magical lifecycle transition does not preserve scope provenance.");
        return added.Select(x => ReceiptId(x.EventId)).ToArray();
    }
}

/// <summary>Null Expected means independently authorized first scope establishment
/// from the explicit empty prior, not implicit initialization. Never use this
/// for external targets or uncommitted activation payloads.</summary>
public sealed record CharacterMagicLifecycleChange(CharacterMagicLifecycleState? Expected,
    CharacterMagicLifecycleState EvaluatedPrior, CharacterMagicLifecycleState Next)
{
    public string[] Validate(Guid characterId)
    {
        var prior = EvaluatedPrior.Encode();
        if (characterId == Guid.Empty || EvaluatedPrior.ScopeId != characterId.ToString("D") ||
            (Expected is null
                ? EvaluatedPrior.Revision != 0 || EvaluatedPrior.Occurrences.Length != 0 ||
                    EvaluatedPrior.Receipts.Length != 0
                : Expected.Encode() != prior))
            throw new ArgumentException("Magical lifecycle change does not bind the saved scope.");
        return CharacterMagicLifecycleState.ValidateTransition(EvaluatedPrior, Next);
    }
}
