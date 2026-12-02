namespace CharacterSheet.Domain.Characters;

/// <summary>Read-only persisted provenance at a single root revision.
/// No authority claims, receipt digests or rules resolution exposed.</summary>
public sealed record CharacterMagicDisplaySnapshot(
    IReadOnlyList<CharacterSpellAcquisitionReceipt> Acquisitions,
    CharacterMagicLifecycleState? Lifecycle);
