using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record NativeMagicEntitlementView(string SpellId, string GrantId, string SourceId,
    string OccurrenceId, string CastingAbility, int Level, int[] CompatibleMethods,
    string PaymentRoute, string? AcquisitionEventId, bool Verbal, bool Somatic, bool Material,
    int? ReviewedMinimumTier = null, int? ReviewedMaximumTier = null,
    string? AcquisitionGrantSourceId = null, string? AcquisitionGrantOccurrenceId = null,
    string? AttackProfileStatus = null, string? AttackDelivery = null,
    OrdinaryWeaponAttackOptionPresentationView? AttackAccuracy = null,
    string? AttackAccuracyReason = null);
public sealed record NativeMagicCandidateView(string SpellId, int Level);
public sealed record NativeMagicOpportunityView(string Id, string ClassId, Guid OccurrenceId,
    int ClassLevel, int Operation, int MaximumAccessLevel, int Category,
    IReadOnlyList<NativeMagicCandidateView> Candidates,
    IReadOnlyList<NativeMagicEntitlementView> PriorSelections,
    string? GrantSourceId = null, string? GrantOccurrenceId = null);
public sealed record NativeMagicAccessView(string Status, long? Revision = null,
    IReadOnlyList<NativeMagicEntitlementView>? Entitlements = null,
    IReadOnlyList<NativeMagicOpportunityView>? Opportunities = null, bool CastingAvailable = false,
    string? Reason = null, NativePendingTableCastView? PendingCast = null, bool TablePaymentAvailable = false,
    int? PactPaymentTier = null, bool TableOrdinaryRestAvailable = false);
public sealed record NativePendingTableCastView(CharacterMagicCastIdentity Identity, CharacterMagicRollRequirement RollRequirement,
    string? GestureManipulatorId);
