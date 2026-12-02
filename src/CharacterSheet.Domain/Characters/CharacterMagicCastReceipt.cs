using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CharacterSheet.Domain.Characters;

// Wire-shaped identities from B. No local casting qualification or rule arithmetic.
public sealed record CharacterMagicCastIdentity(string CasterId, string EventId,
    string RulesetId, string Fingerprint, string GrantId, string OccurrenceId,
    string SpellId, string FormId, int Method, int ActualTier, int TimingIndex,
    string TargetRef, string? EncounterId, int PaymentRoute);
public sealed record CharacterMagicCastTiming(string Unit, int Count, int Index);
public sealed record CharacterMagicCastAdjustment(string AuthorizationId,
    bool WaiveVerbal, bool WaiveSomatic, bool WaiveMaterial, int? EffectiveTier);
public sealed record CharacterMagicCastContext(CharacterMagicCastIdentity Identity,
    string SourceId, string CastingAbility, int MinimumAccessTier, int EffectiveTier,
    CharacterMagicCastTiming Timing, string? ModificationId = null,
    CharacterMagicCastAdjustment? Adjustment = null);
public enum CharacterMagicCastState { Initiated, Completed, Interrupted }
public sealed record CharacterMagicCastEvent(CharacterMagicCastContext Context,
    CharacterMagicCastState State, long InitiatedRevision, string ActionClaimId,
    string? PaymentClaimId, bool SettlementPending = false);

/// <summary>Canonical Core roll requirement, not an outcome or payment.</summary>
public sealed record CharacterMagicRollRequirement(string DefinitionId, string SourceRelease, int SourcePage,
    string ComponentId, int DiceCount, int Faces, bool TemporaryHitPoints)
{
    public bool Valid() => !string.IsNullOrWhiteSpace(DefinitionId) && DefinitionId.Length <= 160 &&
        !string.IsNullOrWhiteSpace(SourceRelease) && SourceRelease.Length <= 160 && SourcePage > 0 &&
        !string.IsNullOrWhiteSpace(ComponentId) && ComponentId.Length <= 160 &&
        DiceCount is >= 0 and <= 100 && Faces is >= 1 and <= 1000;
}

/// <summary>Table facts only. The configured host policy, verified owner,
/// saved sources and Core planners, not this record, authorize their use.</summary>
public sealed record CharacterMagicTableFacts(bool OutsideEncounter, bool ActionAuthorized,
    bool PhysicalRequirementsMet, bool TargetEligible, bool NoOtherRequirements,
    string? GestureManipulatorId, bool ProcedureCompleted = false,
    bool ProcedureInterrupted = false, int[]? Rolls = null, int? TemporaryChoice = null)
{
    public bool Valid(int phase) => phase is >= 0 and <= 3 && OutsideEncounter &&
        (phase == 3 || ActionAuthorized && PhysicalRequirementsMet && TargetEligible && NoOtherRequirements) &&
        (GestureManipulatorId is null || GestureManipulatorId is { Length: > 0 and <= 160 } id &&
            id == id.Trim() && !id.Any(char.IsControl)) &&
        ProcedureCompleted == (phase == 2) && ProcedureInterrupted == (phase == 3) &&
        (phase == 2 ? Rolls is { Length: <= 100 } && Rolls.All(r => r is >= 1 and <= 1000) &&
            TemporaryChoice is null or 0 or 1 : Rolls is null && TemporaryChoice is null);
}

/// <summary>Durable policy and actual table evidence associated with a phase.
/// The roll spec is from Core, not the client; rolled values are declarations.</summary>
public sealed record CharacterMagicTableCastEvidence(Guid ActorId, long OriginRevision,
    string PolicyId, CharacterMagicRollRequirement RollRequirement, CharacterMagicTableFacts Facts)
{
    public const string LocalPolicy = "owner-table-local-immediate-v1";
    public bool Valid(CharacterMagicCastEvent e) => ActorId != Guid.Empty && OriginRevision > 0 &&
        PolicyId == LocalPolicy && RollRequirement is not null && RollRequirement.Valid() && Facts is not null &&
        Facts.Valid((int)e.State + 1) && e.Context.Identity is {
            EncounterId: null, FormId: "base", Method: 0, PaymentRoute: 0 } id &&
        id.CasterId == id.TargetRef && e.Context.Timing is { Unit: "action", Count: 1 } &&
        (e.State != CharacterMagicCastState.Completed ||
            Facts.Rolls!.Length == RollRequirement.DiceCount &&
            Facts.Rolls.All(r => r <= RollRequirement.Faces) &&
            (RollRequirement.TemporaryHitPoints || Facts.TemporaryChoice is null));
}

/// <summary>One verified phase receipt on the existing event table. The cast
/// ID is stable across phases; the phase receipt ID is distinct from it.
/// The current event is reconstructed, not duplicated in a second live store.</summary>
public sealed record CharacterMagicCastReceipt(long ExpectedRevision, CharacterMagicCastEvent Event,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    CharacterMagicTableCastEvidence? TableEvidence = null)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? x) => x is { Length: > 0 and <= 256 } &&
        x == x.Trim() && !x.Any(char.IsControl);

    public string ReceiptId => "native-cast:" + Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new[] {
            Event.Context.Identity.EventId,
            Event.State == CharacterMagicCastState.Initiated ? "initiate" : "terminal"
        }))));

    public string Encode()
    {
        var e = Event;
        var c = e?.Context;
        var id = c?.Identity;
        if (id is null || !Guid.TryParseExact(id.CasterId, "D", out var caster) || caster == Guid.Empty ||
            id.CasterId != caster.ToString("D") || !Id(id.EventId) ||
            id.RulesetId != "first-party-001" || id.Fingerprint is not { Length: 64 } ||
            !id.Fingerprint.All(char.IsAsciiHexDigitLower) || !Id(id.GrantId) ||
            !Id(id.OccurrenceId) || !Id(id.SpellId) || !Id(id.FormId) || !Id(id.TargetRef) ||
            id.EncounterId is not null && !Id(id.EncounterId) ||
            id.Method is < 0 or > 4 || id.ActualTier is < 0 or > 9 || id.TimingIndex < 0 ||
            id.PaymentRoute is not (0 or 1) || !Id(c!.SourceId) || !Id(c.CastingAbility) ||
            c.MinimumAccessTier is < 0 or > 9 || c.EffectiveTier is < 0 or > 9 ||
            c.Timing is not { Count: > 0 } timing || !Id(timing.Unit) || timing.Index != id.TimingIndex ||
            c.Adjustment is { } adjustment && (!Id(adjustment.AuthorizationId) ||
                adjustment.AuthorizationId != c.ModificationId || adjustment.EffectiveTier is < 0 or > 9) ||
            c.Adjustment is null && c.ModificationId is not null ||
            !Enum.IsDefined(e!.State) || ExpectedRevision is < 0 or long.MaxValue ||
            e.InitiatedRevision < 0 || !Id(e.ActionClaimId) ||
            (id.PaymentRoute == 0 ? !Id(e.PaymentClaimId) : e.PaymentClaimId is not null) ||
            (e.State == CharacterMagicCastState.Interrupted) != e.SettlementPending ||
            (e.State == CharacterMagicCastState.Initiated ?
                e.InitiatedRevision != ExpectedRevision : e.InitiatedRevision >= ExpectedRevision))
            throw new ArgumentException("Invalid verified casting event receipt.");
        if (TableEvidence is not null && !TableEvidence.Valid(e))
            throw new ArgumentException("Invalid local table casting evidence.");
        return JsonSerializer.Serialize(this, Wire);
    }

    public static CharacterMagicCastReceipt Decode(string encoded)
    {
        try
        {
            var receipt = JsonSerializer.Deserialize<CharacterMagicCastReceipt>(encoded, Wire)
                ?? throw new ArgumentException("Invalid casting receipt.");
            if (receipt.Encode() != encoded) throw new ArgumentException("Noncanonical casting receipt.");
            return receipt;
        }
        catch (JsonException e) { throw new ArgumentException("Invalid casting receipt.", e); }
    }

    public static bool MatchesPrior(CharacterMagicCastEvent? prior, CharacterMagicCastReceipt next)
    {
        next.Encode();
        if (next.Event.State == CharacterMagicCastState.Initiated) return prior is null;
        return prior is { State: CharacterMagicCastState.Initiated } &&
            next.Event == (prior with { State = next.Event.State, SettlementPending = next.Event.SettlementPending });
    }
}

/// <summary>Exact inventory quantity transitions resolved by Core, not
/// arbitrary material costs supplied by a player.</summary>
public sealed record CharacterMagicMaterialDebit(Guid OccurrenceId, int ExpectedQuantity, int NextQuantity);

/// <summary>The enclosing trusted planner must independently authorize the
/// action claim and every effect/other cost. This is a persistence change,
/// not proof that any encounter or target-side mutation can commit here.</summary>
public sealed record CharacterMagicCastChange(CharacterMagicCastEvent? Expected,
    CharacterMagicCastReceipt Next, IReadOnlyList<CharacterMagicMaterialDebit>? Materials = null);
