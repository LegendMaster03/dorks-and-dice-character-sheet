namespace CharacterSheet.Application.Characters;

public sealed record NativeMagicEntitlementView(string SpellId, string GrantId, string SourceId,
    string OccurrenceId, string CastingAbility, int Level, int[] CompatibleMethods,
    string PaymentRoute, string? AcquisitionEventId, bool Verbal, bool Somatic, bool Material);
public sealed record NativeMagicCandidateView(string SpellId, int Level);
public sealed record NativeMagicOpportunityView(string Id, string ClassId, Guid OccurrenceId,
    int ClassLevel, int Operation, int MaximumAccessLevel, int Category,
    IReadOnlyList<NativeMagicCandidateView> Candidates,
    IReadOnlyList<NativeMagicEntitlementView> PriorSelections);
public sealed record NativeMagicAccessView(string Status, long? Revision = null,
    IReadOnlyList<NativeMagicEntitlementView>? Entitlements = null,
    IReadOnlyList<NativeMagicOpportunityView>? Opportunities = null, bool CastingAvailable = false,
    string? Reason = null);
